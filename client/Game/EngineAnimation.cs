using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace BetterPerformance.Game;

// Lets chosen animators sit out frames inside the engine's own animation update, so the others still run in parallel. An animator that
// runs again receives the time of all frames it missed.
internal static unsafe class EngineAnimation
{
    public enum Preparation : byte { Usual, None, Late }

    public struct Slot
    {
        public nint Animator;
        public nint Graph;
        public float Time;
        // The time covered by what the animator currently reports.
        public float Step;
        public bool Runs;
        public bool Seen;
        public bool SatOut;
        public Preparation Prepared;
    }

    private struct List
    {
        public nint* Items;
        public nint Label;
        public nint Count;
        public nint Capacity;
    }

    private const int MaxSlots = 256;
    private const int UpdateAvatars = 0x8EFD20, PrepareFrame = 0x10CEAD0;
    private const int OutputGraph = 0x28, OutputAnimator = 0xC0, AnimatorOutputs = 0x190, GraphTime = 0x38;
    private const int JobSize = 0x50, JobGraph = 0x48;

    public static readonly Slot* Slots = (Slot*)NativeMemory.AllocZeroed(MaxSlots, (nuint)sizeof(Slot));

    private static nint* _kept;
    private static nint _keptSize;
    private static readonly nint* Late = (nint*)NativeMemory.Alloc(MaxSlots, (nuint)sizeof(nint));
    private static readonly nint* Batch = (nint*)NativeMemory.Alloc(MaxSlots, (nuint)sizeof(nint));
    private static readonly float* LateTimes = (float*)NativeMemory.Alloc(MaxSlots, sizeof(float));

    private static nint _updateAvatars, _prepareFrame;
    private static Action? _animated;
    private static volatile int _count;
    private static float _frameTime;

    public static void Install(Action animated)
    {
        _animated = animated;
        var prepareFrame = NativeHook.Code("UnityPlayer.dll", PrepareFrame, [0x48, 0x89, 0x5C, 0x24, 0x10, 0x57, 0x48, 0x83, 0xEC, 0x40, 0x8B, 0xC2, 0x4C, 0x8D, 0x44, 0x24, 0x50]);
        var updateAvatars = NativeHook.Code("UnityPlayer.dll", UpdateAvatars, [0x48, 0x8B, 0xC4, 0x48, 0x89, 0x58, 0x10, 0x44, 0x88, 0x48, 0x20, 0x44, 0x88, 0x40, 0x18, 0x48, 0x89, 0x48, 0x08]);
        NativeHook.Install(prepareFrame, (nint)(delegate* unmanaged<byte*, uint, void>)&OnPrepareFrame, ref _prepareFrame);
        NativeHook.Install(updateAvatars, (nint)(delegate* unmanaged<List*, byte, byte, byte, void>)&OnUpdateAvatars, ref _updateAvatars);
    }

    // Only between two animation updates, while no job reads the slots.
    public static void Use(int count, float frameTime)
    {
        _frameTime = frameTime;
        _count = Math.Min(count, MaxSlots);
    }

    private static int FindGraph(nint graph)
    {
        for (int slot = 0, count = _count; slot < count; slot++)
            if (Slots[slot].Graph == graph) return slot;
        return -1;
    }

    private static void Learn(nint animator, nint graph)
    {
        for (int index = 0, count = _count; index < count; index++)
        {
            ref var slot = ref Slots[index];
            if (slot.Animator != animator) continue;
            // The engine blends all outputs of an animator, so they cannot be updated apart.
            var single = *(nint*)(animator + AnimatorOutputs) == 1;
            if (slot.Graph == 0 && single && FindGraph(graph) < 0)
            {
                slot.Graph = graph;
                slot.Step = _frameTime;
            }
            // Otherwise it is forgotten next frame, because the worker threads have already gone by the old graph.
            slot.Seen = single && slot.Graph == graph;
            return;
        }
    }

    // Runs on the engine's worker threads, once per animation graph.
    [UnmanagedCallersOnly, MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void OnPrepareFrame(byte* jobs, uint index)
    {
        var job = jobs + index * JobSize;
        var graph = *(nint*)(job + JobGraph);
        var prepare = (delegate* unmanaged<byte*, uint, void>)_prepareFrame;
        var found = FindGraph(graph);
        if (found >= 0)
        {
            ref var slot = ref Slots[found];
            if (!slot.Runs)
            {
                slot.Prepared = Preparation.None;
                return;
            }
            if (slot.Time > _frameTime)
            {
                slot.Prepared = Preparation.Late;
                var late = stackalloc byte[JobSize];
                Unsafe.CopyBlock(late, job, JobSize);
                var scale = slot.Time / _frameTime;
                // The three clocks a graph can follow.
                for (var clock = 0; clock < 3; clock++) ((float*)late)[clock] *= scale;
                prepare(late, 0);
                return;
            }
            slot.Prepared = Preparation.Usual;
            slot.Step = _frameTime;
        }
        prepare(jobs, index);
    }

    // Runs twice per frame with the same list, which must therefore stay as it is: "evaluate" plays the animations and moves the
    // characters, "write" sets the bones.
    [UnmanagedCallersOnly, MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void OnUpdateAvatars(List* outputs, byte evaluate, byte write, byte third)
    {
        var original = (delegate* unmanaged<List*, byte, byte, byte, void>)_updateAvatars;
        // A single output is an update EFT asked for by hand.
        if (_count == 0 || outputs->Count <= 1)
        {
            original(outputs, evaluate, write, third);
            return;
        }

        if (_keptSize < outputs->Count)
        {
            _keptSize = outputs->Count * 2;
            _kept = (nint*)NativeMemory.Realloc(_kept, (nuint)(_keptSize * sizeof(nint)));
        }
        nint kept = 0;
        int late = 0;
        for (nint index = 0; index < outputs->Count; index++)
        {
            var output = outputs->Items[index];
            var graph = *(nint*)(output + OutputGraph);
            Learn(*(nint*)(output + OutputAnimator), graph);
            // What the worker threads did decides. A graph they left out must not be used, whichever animator it belongs to by now.
            var found = FindGraph(graph);
            if (found >= 0 && Slots[found].Prepared != Preparation.Usual)
            {
                ref var slot = ref Slots[found];
                if (slot.Prepared == Preparation.None)
                {
                    slot.SatOut = true;
                    continue;
                }
                slot.Step = slot.Time;
                LateTimes[late] = slot.Time;
                Late[late++] = output;
                continue;
            }
            _kept[kept++] = output;
        }

        for (nint index = 0; index < kept; index++)
        {
            var time = (float)*(double*)(*(nint*)(_kept[index] + OutputGraph) + GraphTime);
            if (time != _frameTime) continue;
            (_kept[0], _kept[index]) = (_kept[index], _kept[0]);
            break;
        }
        if (kept > 0) Run(_kept, kept);
        // The engine takes the time of a whole batch from its first output, so each batch holds only equal times.
        while (late > 0)
        {
            var time = LateTimes[0];
            int same = 0, rest = 0;
            for (var index = 0; index < late; index++)
            {
                if (LateTimes[index] == time) Batch[same++] = Late[index];
                else
                {
                    LateTimes[rest] = LateTimes[index];
                    Late[rest++] = Late[index];
                }
            }
            Run(Batch, same);
            late = rest;
        }

        if (evaluate == 0) return;
        try { _animated!(); }
        catch (Exception exception) { NativeHook.Report("animation", exception); }

        void Run(nint* items, nint count)
        {
            // An odd capacity marks memory the list does not own.
            var batch = new List { Items = items, Label = outputs->Label, Count = count, Capacity = (count << 1) | 1 };
            original(&batch, evaluate, write, third);
        }
    }
}

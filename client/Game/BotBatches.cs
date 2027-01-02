using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using EFT;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SPTushonka.Reflection.Il2Cpp;
using SPTushonka.Reflection.Patching;
using LoadBots = EFT.ClientBackendSession._LoadBots_d__234;

namespace BetterPerformance.Game;

// SPT answers every request for bots with a whole batch, 45 of each kind, and EFT builds all of them within one frame, a freeze of
// 70-200 ms. This builds them over many frames and only then lets EFT go on with the answer.
internal sealed unsafe class BotBatches(Settings settings) : IOptimisation {
    private const double FrameMilliseconds = 1;
    private const int ObjectHeaderSize = 16;
    private const int AnswerArrived = 0;

    private sealed class Batch(LoadBots request, nint state, nint method, Il2CppReferenceArray<ProfileDescriptor> bots) {
        // Keeps the request alive, which nothing in EFT refers to while it waits here.
        public readonly LoadBots Request = request;
        public readonly nint State = state, Method = method;
        public readonly Il2CppReferenceArray<ProfileDescriptor> Bots = bots;
        public int Next;
    }

    private static readonly Queue<Batch> Waiting = new();
    private static readonly Dictionary<nint, EFT.Profile> Built = [];
    private static nint _goOn;
    private static bool _installed, _active;

    public string Name => "BotBatches";
    public bool Enabled => _installed && settings.BotBatches.Value;

    public static void Install() {
        new BuildPatch().Enable();
        NativeHook.Install(NativeHook.Method(typeof(LoadBots), nameof(LoadBots.MoveNext)), (nint)(delegate* unmanaged<nint, nint, void>)&OnGoOn, ref _goOn);
        _installed = true;
    }

    public void Start() => _active = true;

    public void Tick(float deltaTime) {
        if (!Waiting.TryPeek(out var batch)) return;
        var started = Stopwatch.GetTimestamp();
        while (batch.Next < batch.Bots.Length) {
            var bot = batch.Bots[batch.Next++];
            Built[bot.Pointer] = new EFT.Profile(bot);
            if (Stopwatch.GetElapsedTime(started).TotalMilliseconds >= FrameMilliseconds) return;
        }
        Finish();
    }

    // EFT builds what is still missing itself.
    public void Stop() {
        _active = false;
        while (Waiting.Count > 0) Finish();
    }

    private static void Finish() {
        var batch = Waiting.Dequeue();
        ((delegate* unmanaged<nint, nint, void>)_goOn)(batch.State, batch.Method);
        GC.KeepAlive(batch);
        Built.Clear();
    }

    [UnmanagedCallersOnly]
    private static void OnGoOn(nint state, nint method) {
        try {
            if (_active && *(int*)state == AnswerArrived && MainThread.IsCurrent) {
                var request = new LoadBots(state - ObjectHeaderSize);
                var answer = request.__u__1.m_task;
                if (answer.IsCompletedSuccessfully && answer.Result is { } bots) {
                    Waiting.Enqueue(new Batch(request, state, method, bots));
                    return;
                }
            }
        }
        catch (Exception exception) { NativeHook.Report("LoadBots", exception); }
        ((delegate* unmanaged<nint, nint, void>)_goOn)(state, method);
    }

    private sealed class BuildPatch : ModulePatch {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(ClientBackendSession.__c), nameof(ClientBackendSession.__c._LoadBots_b__234_2));

        [PatchPrefix]
        private static bool Prefix(ProfileDescriptor descriptor, ref EFT.Profile __result) {
            if (descriptor is null || !Built.TryGetValue(descriptor.Pointer, out var profile)) return true;
            __result = profile;
            return false;
        }
    }
}

using System.Diagnostics;
using BepInEx.Logging;
using BetterPerformance.Pure;
using UnityEngine.Profiling;
using UnityEngine.Scripting;

namespace BetterPerformance.Game;

// SPT needs garbage collection on in raids, because bots allocate too much to go without. This runs it in short steps instead
// of Unity's slices of up to 3 ms per frame.
internal sealed class PacedCollection(Settings settings, ManualLogSource log) : IOptimisation
{
    private const float MemoryCheckSeconds = 1f;
    // With less free memory than this, leave it to Unity.
    private const long MinimumFreeBytes = 1536L << 20;

    // Keep this when switched off, otherwise the benchmark's "on" sections would skip collections.
    private CollectionPacer? _pacer;
    private long _freeBytes;
    private float _untilMemoryCheck;
    private bool _running;
    private double _longestStepMs;

    public string Name => "PacedCollection";
    public bool Enabled => settings.PacedCollection.Value;

    public void Start()
    {
        // Otherwise another mod or the server already controls it.
        if (GarbageCollector.GCMode != GarbageCollector.Mode.Enabled) return;
        _pacer ??= new CollectionPacer(Profiler.GetMonoUsedSizeLong(), MinimumFreeBytes);
        _untilMemoryCheck = 0f;
        _longestStepMs = 0;
        _running = true;
        GarbageCollector.GCMode = GarbageCollector.Mode.Manual;
    }

    public void Tick(float deltaTime)
    {
        if (!_running || _pacer == null) return;
        _untilMemoryCheck -= deltaTime;
        if (_untilMemoryCheck <= 0f)
        {
            _untilMemoryCheck = MemoryCheckSeconds;
            _freeBytes = Native.AvailablePhysicalBytes();
            // EFT switches back to automatic after every full collection.
            var mode = GarbageCollector.GCMode;
            if (mode == GarbageCollector.Mode.Disabled) { _running = false; return; }
            if (mode != GarbageCollector.Mode.Manual) GarbageCollector.GCMode = GarbageCollector.Mode.Manual;
        }
        var used = Profiler.GetMonoUsedSizeLong();
        var action = _pacer.Next(used, _freeBytes, (long)settings.CollectAfterMegabytes.Value << 20, deltaTime);
        if (action == PacerAction.Collect) Step(_pacer);
        else if (action == PacerAction.HandBack)
        {
            log.LogWarning(FormattableString.Invariant($"BP_GC_HANDED_BACK freeMb={(_freeBytes >> 20)} collecting={_pacer.Collecting}"));
            Stop();
            _pacer.Reset(used);
        }
    }

    public void Stop()
    {
        if (!_running) return;
        _running = false;
        if (GarbageCollector.GCMode == GarbageCollector.Mode.Manual) GarbageCollector.GCMode = GarbageCollector.Mode.Enabled;
        log.LogDebug(FormattableString.Invariant($"BP_GC cyclesTotal={(_pacer?.CompletedCycles)} longestStepMs={_longestStepMs:0.##}"));
    }

    private void Step(CollectionPacer pacer)
    {
        var nanoseconds = (ulong)(settings.CollectionStepMs.Value * 1_000_000f) * (ulong)pacer.Boost;
        var started = Stopwatch.GetTimestamp();
        var unfinished = GarbageCollector.CollectIncremental(nanoseconds);
        _longestStepMs = Math.Max(_longestStepMs, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        if (!unfinished) pacer.CycleCompleted(Profiler.GetMonoUsedSizeLong());
    }
}

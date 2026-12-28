using System.Numerics;
using BepInEx.Logging;

namespace BetterPerformance.Game;

internal sealed class MainThreadPriority(Settings settings) : IOptimisation
{
    private int _original;

    public string Name => "MainThreadPriority";
    public bool Enabled => settings.MainThreadPriority.Value;

    public void Start()
    {
        var thread = Native.GetCurrentThread();
        _original = Native.GetThreadPriority(thread);
        Native.SetThreadPriority(thread, Math.Max(_original, Native.PriorityAboveNormal));
    }

    public void Tick(float deltaTime) { }
    public void Stop() => Native.SetThreadPriority(Native.GetCurrentThread(), _original);
}

// EFT's "use only physical cores" halves the processors after Unity has already created one worker per logical processor, so
// twice as many workers as processors compete.
internal sealed class AllProcessors(Settings settings, ManualLogSource log) : IOptimisation
{
    private nuint _original;

    public string Name => "AllProcessors";
    public bool Enabled => settings.AllProcessors.Value;

    public void Start()
    {
        var (process, system) = Native.Affinity();
        if (process == system || !Native.SetAffinity(system)) return;
        _original = process;
        log.LogDebug(FormattableString.Invariant($"BP_AFFINITY processors={(BitOperations.PopCount((ulong)system))} before={(BitOperations.PopCount((ulong)process))}"));
    }

    public void Tick(float deltaTime) { }

    public void Stop()
    {
        if (_original == 0) return;
        Native.SetAffinity(_original);
        _original = 0;
    }
}

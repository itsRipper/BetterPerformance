using Comfort.Common;
using EFT;
using UnityEngine.Profiling;
using UnityEngine.Scripting;

namespace BetterPerformance.Game;

// The last step of a garbage collection can't be split and stops EFT for about 40 ms. This runs one while the inventory covers
// the screen and, with enough free memory, lets EFT wait longer before it starts its own, so fewer of them fall into a fight.
internal sealed unsafe class QuietCollection(Settings settings) : IOptimisation
{
    private const long WorthwhileBytes = 64L << 20;
    // The inventory is still building its window right after it opens.
    private const float SettleSeconds = 0.5f;
    private const float CheckSeconds = 1f;
    // Waiting longer adds up to 1 GB with plenty, 250 MB with enough.
    private const long PlentyBytes = 3L << 30, EnoughBytes = 3L << 29;
    private const long UsualDivisor = 3, EnoughDivisor = 2, PlentyDivisor = 1;
    private const int LimitDivision = 0x6796CD, LimitStore = 0x67971C, Divisor = 0x75DD020, Limit = 0x75E1340;

    // The collector starts once the new objects exceed a limit, which it divides by the first value and keeps in the second.
    private static long* _divisor, _limit;

    private long _baseline;
    private float _openFor, _untilCheck;

    public string Name => "QuietCollection";
    public bool Enabled => settings.QuietCollection.Value;

    public static void Install()
    {
        var game = NativeHook.Code("GameAssembly.dll", LimitDivision, [0x48, 0xF7, 0x35, 0x4C, 0x39, 0xF6, 0x06]) - LimitDivision;
        NativeHook.Code("GameAssembly.dll", LimitStore, [0x4C, 0x8B, 0x0D, 0x1D, 0x7C, 0xF6, 0x06]);
        if (*(long*)(game + Divisor) != UsualDivisor) return;
        _limit = (long*)(game + Limit);
        _divisor = (long*)(game + Divisor);
    }

    public void Start()
    {
        _baseline = Profiler.GetMonoUsedSizeLong();
        _openFor = _untilCheck = 0f;
    }

    public void Tick(float deltaTime)
    {
        _untilCheck -= deltaTime;
        if (_untilCheck <= 0f)
        {
            _untilCheck = CheckSeconds;
            // Every finished collection lowers it.
            _baseline = Math.Min(_baseline, Profiler.GetMonoUsedSizeLong());
            var free = Native.AvailablePhysicalBytes();
            Divide(free >= PlentyBytes ? PlentyDivisor : free >= EnoughBytes ? EnoughDivisor : UsualDivisor);
        }

        var player = Singleton<GameWorld>.Instance.MainPlayer;
        if (player == null || !player.IsInventoryOpened)
        {
            _openFor = 0f;
            return;
        }
        var settled = _openFor >= SettleSeconds;
        _openFor += deltaTime;
        if (settled || _openFor < SettleSeconds) return;
        var used = Profiler.GetMonoUsedSizeLong();
        // In any other mode the server or another mod is in charge.
        if (used - _baseline < WorthwhileBytes || GarbageCollector.GCMode != GarbageCollector.Mode.Enabled) return;
        // Starts a collection. Unity finishes it within the next frames, and further calls would start a second one.
        GarbageCollector.CollectIncremental(nanoseconds: 1);
        _baseline = used;
    }

    public void Stop() => Divide(UsualDivisor);

    private static void Divide(long divisor)
    {
        if (_divisor == null || *_divisor == divisor) return;
        // The limit is only computed again after the next collection.
        *_limit = *_limit * *_divisor / divisor;
        *_divisor = divisor;
    }
}

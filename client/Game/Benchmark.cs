using System.Diagnostics;
using BepInEx.Logging;
using EFT.Communications;
using BetterPerformance.Pure;

namespace BetterPerformance.Game;

internal sealed class Benchmark(Settings settings, Optimisations optimisations, ManualLogSource log)
{
    private const int Blocks = 8;
    private const double SettleSeconds = 2;

    private readonly List<FrameStats> _results = [];
    private readonly List<float> _frames = new(16384);
    private long _blockStart;
    private long _lastFrame;
    private string _map = "";

    public bool Running { get; private set; }

    public void Toggle(string map)
    {
        if (Running)
        {
            Cancel();
            Notify("Better Performance benchmark cancelled");
            return;
        }
        _results.Clear();
        Running = true;
        _map = map;
        StartBlock();
        Notify(FormattableString.Invariant($"Better Performance benchmark started: {Blocks * (settings.BenchmarkBlockSeconds.Value + SettleSeconds):0} seconds. Keep doing the same thing."));
    }

    public void Tick()
    {
        if (!Running) return;
        var now = Stopwatch.GetTimestamp();
        var elapsed = Stopwatch.GetElapsedTime(_blockStart, now).TotalSeconds;
        if (elapsed >= SettleSeconds) _frames.Add((float)Stopwatch.GetElapsedTime(_lastFrame, now).TotalMilliseconds);
        _lastFrame = now;
        if (elapsed < SettleSeconds + settings.BenchmarkBlockSeconds.Value) return;
        _results.Add(FrameStats.From(_frames));
        if (_results.Count < Blocks) StartBlock();
        else Finish();
    }

    public void Cancel()
    {
        Running = false;
        optimisations.Suspended = false;
    }

    private void StartBlock()
    {
        optimisations.Suspended = !Comparison.IsOn(_results.Count);
        _frames.Clear();
        _blockStart = _lastFrame = Stopwatch.GetTimestamp();
    }

    private void Finish()
    {
        Cancel();
        var report = $"map {_map}, compared: {optimisations.Active}{Environment.NewLine}{Environment.NewLine}{Comparison.Report(_results)}";
        var path = Reports.Write("benchmark", report);
        log.LogDebug($"BP_BENCHMARK {path}{Environment.NewLine}{report}");
        Notify("Better Performance benchmark finished: BepInEx\\BetterPerformance");
    }

    private static void Notify(string message) => NotificationManager.DisplayMessageNotification(message);
}

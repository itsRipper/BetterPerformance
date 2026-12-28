using System.Globalization;
using System.Text;

namespace BetterPerformance.Pure;

public readonly record struct FrameStats(int Frames, double AverageFps, double OnePercentLowFps, double P99Ms, double WorstMs)
{
    public static FrameStats From(IReadOnlyList<float> milliseconds)
    {
        if (milliseconds.Count == 0) return default;
        var sorted = milliseconds.ToArray();
        Array.Sort(sorted);
        double total = 0;
        foreach (var frame in sorted) total += frame;
        var slow = Math.Max(1, sorted.Length / 100);
        double slowest = 0;
        for (var index = sorted.Length - slow; index < sorted.Length; index++) slowest += sorted[index];
        return new FrameStats(sorted.Length, 1000 * sorted.Length / total, 1000 * slow / slowest,
            sorted[Math.Min(sorted.Length - 1, sorted.Length * 99 / 100)], sorted[^1]);
    }
}

public static class Comparison
{
    // Off-on, on-off, ... so a raid that slowly gets heavier doesn't favour one side.
    public static bool IsOn(int block) => block % 4 is 1 or 2;

    public static string Report(IReadOnlyList<FrameStats> blocks)
    {
        var text = new StringBuilder();
        for (var block = 0; block < blocks.Count; block++)
        {
            var stats = blocks[block];
            text.AppendLine(FormattableString.Invariant(
                $"{(IsOn(block) ? "on " : "off")}  fps {stats.AverageFps,6:0.0}  1% low {stats.OnePercentLowFps,6:0.0}  p99 {stats.P99Ms,6:0.00} ms  worst {stats.WorstMs,7:0.00} ms  frames {stats.Frames}"));
        }
        text.AppendLine();
        text.AppendLine(Verdict("Average FPS", blocks, stats => stats.AverageFps));
        text.AppendLine(Verdict("1% low FPS ", blocks, stats => stats.OnePercentLowFps));
        return text.ToString();
    }

    public static double[] Changes(IReadOnlyList<FrameStats> blocks, Func<FrameStats, double> value)
    {
        var changes = new double[blocks.Count / 2];
        for (var pair = 0; pair < changes.Length; pair++)
        {
            var first = value(blocks[pair * 2]);
            var second = value(blocks[pair * 2 + 1]);
            var (off, on) = IsOn(pair * 2) ? (second, first) : (first, second);
            changes[pair] = 100 * (on - off) / off;
        }
        return changes;
    }

    private static string Verdict(string name, IReadOnlyList<FrameStats> blocks, Func<FrameStats, double> value)
    {
        var changes = Changes(blocks, value);
        var mean = changes.Average();
        // If some pairs got faster and others slower, the difference came from the scene.
        var conclusive = changes.Length >= 4 && changes.All(change => Math.Sign(change) == Math.Sign(mean));
        var pairs = string.Join(", ", changes.Select(change => change.ToString("+0.0;-0.0", CultureInfo.InvariantCulture)));
        return FormattableString.Invariant($"{name}: {mean:+0.0;-0.0} % ({(conclusive ? "all pairs agree" : "NOT CONCLUSIVE, pairs disagree")}: {pairs})");
    }
}

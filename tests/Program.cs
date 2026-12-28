using BetterPerformance.Pure;

var failed = 0;
void Check(string name, bool passed)
{
    if (!passed) failed++;
    Console.WriteLine($"{(passed ? "ok  " : "FAIL")} {name}");
}

const long Mb = 1 << 20;
const long Growth = 256 * Mb;
const long Plenty = 8192 * Mb;
const float Frame = 1f / 100f;

CollectionPacer Pacer() => new(1000 * Mb, 1536 * Mb);

{
    var pacer = Pacer();
    Check("waits below the growth limit", pacer.Next(1255 * Mb, Plenty, Growth, Frame) == PacerAction.Wait);
    Check("collects at the limit", pacer.Next(1256 * Mb, Plenty, Growth, Frame) == PacerAction.Collect);
    Check("keeps collecting although usage falls", pacer.Next(900 * Mb, Plenty, Growth, Frame) == PacerAction.Collect);
    pacer.CycleCompleted(1100 * Mb);
    Check("measures growth from the finished cycle", pacer.Next(1300 * Mb, Plenty, Growth, Frame) == PacerAction.Wait);
    pacer.Next(800 * Mb, Plenty, Growth, Frame);
    Check("follows late sweeping down", pacer.Next(1060 * Mb, Plenty, Growth, Frame) == PacerAction.Collect);
}
{
    var pacer = Pacer();
    Check("hands back when memory is short", pacer.Next(1000 * Mb, 1000 * Mb, Growth, Frame) == PacerAction.HandBack);
    pacer.Next(2000 * Mb, Plenty, Growth, Frame);
    var boosted = 0;
    var action = PacerAction.Collect;
    for (var second = 0; second < 30 && action == PacerAction.Collect; second++)
    {
        action = pacer.Next(3000 * Mb, Plenty, Growth, 1f);
        boosted = Math.Max(boosted, pacer.Boost);
    }
    Check("speeds up, then gives up, when a cycle never ends", boosted == 3 && action == PacerAction.HandBack);
    pacer.Reset(3000 * Mb);
    Check("can start again after giving up", pacer.Next(3000 * Mb, Plenty, Growth, Frame) == PacerAction.Wait);
}

int Run(DetailController controller, float fps, float seconds, float floor = 60f, float cap = 0f)
{
    var changes = 0;
    for (var time = 0f; time < seconds; time += 1f / fps) if (controller.Observe(1f / fps, floor, cap)) changes++;
    return changes;
}
{
    var controller = new DetailController();
    Check("full detail above the floor", Run(controller, 180f, 60f) == 0 && controller.Level == 0);
    controller.Observe(3f, 60f, 0f);
    Check("one long hitch changes nothing", Run(controller, 180f, 5f) == 0);
    Run(controller, 40f, 60f);
    Check("sustained low frame rate reaches the last level", controller.Level == DetailController.MaxLevel);
    Check("no oscillation just above the floor", Run(controller, 65f, 60f) == 0);
    Run(controller, 120f, 60f);
    Check("restores everything with headroom", controller.Level == 0);
}
foreach (var cap in new[] { 30f, 60f, 144f })
{
    var controller = new DetailController();
    Check($"full detail while running at a {cap} FPS cap", Run(controller, cap * 0.995f, 60f, 200f, cap) == 0);
    Run(controller, cap * 0.6f, 60f, 200f, cap);
    var lowered = controller.Level == DetailController.MaxLevel;
    Run(controller, cap * 0.995f, 60f, 200f, cap);
    Check($"lowers and fully restores under a {cap} FPS cap", lowered && controller.Level == 0);
}
{
    // The mod can't see external limiters, and 60 FPS is the most common one.
    var controller = new DetailController();
    Run(controller, 40f, 60f, 50f);
    Run(controller, 59.8f, 60f, 50f);
    Check("restores under an external 60 FPS limiter with the default floor", controller.Level == 0);
}
{
    var setting = new ScaledSetting();
    var value = setting.Apply(3f, 0.8f);
    value = setting.Apply(value, 0.6f);
    Check("scales from the player's value, not the scaled one", Math.Abs(value - 1.8f) < 1e-5f);
    Check("restores the player's value exactly", setting.Restore(value) == 3f);
    setting.Apply(3f, 0.8f);
    value = setting.Apply(2f, 0.5f);
    Check("a value changed in the menu becomes the base", value == 1f && setting.Restore(value) == 2f);
    setting.Apply(3f, 0.8f);
    Check("never overwrites a value changed in the menu", setting.Restore(4f) == 4f);
    Check("untouched setting is left alone", new ScaledSetting().Restore(2.5f) == 2.5f);
}
{
    var frames = Enumerable.Repeat(5f, 990).Concat(Enumerable.Repeat(20f, 10)).ToList();
    var stats = FrameStats.From(frames);
    Check("1% low is the average of the slowest hundredth", Math.Abs(stats.OnePercentLowFps - 50) < 0.01 && Math.Abs(stats.AverageFps - 1000 / 5.15) < 0.01);

    FrameStats Block(double fps) => new(1, fps, fps, 0, 0);
    // No gain from the mod while the raid slowly gets heavier.
    var drift = Enumerable.Range(0, 8).Select(block => Block(200 - block)).ToList();
    var change = Comparison.Changes(drift, stats => stats.AverageFps);
    Check("steady drift cancels out", Math.Abs(change.Average()) < 0.05 && Comparison.Report(drift).Contains("NOT CONCLUSIVE"));
    var better = Enumerable.Range(0, 8).Select(block => Block(Comparison.IsOn(block) ? 110 : 100)).ToList();
    Check("a real gain is reported with its size", Comparison.Changes(better, stats => stats.AverageFps).All(c => Math.Abs(c - 10) < 1e-9) && Comparison.Report(better).Contains("+10.0 % (all pairs agree"));
}
Console.WriteLine(failed == 0 ? "all passed" : $"{failed} failed");
return failed;

using System.Numerics;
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
    // Frame rate with the effect at full quality and lowered. Returns the seconds it was lowered and how often it changed.
    (float Lowered, int Changes) Play(EffectTrial trial, float full, float lowered, float seconds, float cap = 0f)
    {
        var (sum, changes) = (0f, 0);
        for (var time = 0f; time < seconds;)
        {
            var frame = 1f / (trial.Lowered ? lowered : full);
            if (trial.Observe(frame, 50f, cap, true)) changes++;
            if (trial.Lowered) sum += frame;
            time += frame;
        }
        return (sum, changes);
    }
    var trial = new EffectTrial();
    Check("the effect stays above the floor", Play(trial, 55f, 70f, 60f) == (0f, 0));
    Check("the effect stays lowered when that helps", Play(trial, 40f, 52f, 60f) is { Lowered: > 55f, Changes: 1 });
    Check("the effect returns with headroom and stays", Play(trial, 90f, 110f, 60f) is { Lowered: < 10f, Changes: 1 } && !trial.Lowered);
    trial = new EffectTrial();
    Check("the effect returns at once when lowering it doesn't help", Play(trial, 40f, 41f, 60f) is { Lowered: < 3f, Changes: 2 });
    trial = new EffectTrial();
    Check("rarely switches when only the lowered effect reaches the floor", Play(trial, 45f, 60f, 600f).Changes < 11);
    trial = new EffectTrial();
    Play(trial, 36f, 46f, 20f, 60f);
    var wasLowered = trial.Lowered;
    Play(trial, 59.8f, 59.8f, 60f, 60f);
    Check("the effect returns under a 60 FPS cap", wasLowered && !trial.Lowered);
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
{
    System.Numerics.Vector3 bot = new(0, 0, 0), target = new(250, 0, 0), besideTarget = new(250, 0, 6);
    var memory = new PathMemory();
    memory.RememberFailure(bot, target);
    Check("skips only the search that failed", memory.KnownToFail(bot, target) && !memory.KnownToFail(bot, besideTarget) && !memory.KnownToFail(target, bot));
    memory.Clear();
    Check("forgets everything in the next frame", !memory.KnownToFail(bot, target));
    Check("looks back only from a target that could not be reached", !memory.MayBeCutOff(target));
    memory.RememberFailure(bot, target);
    Check("looks back from any place to that target", memory.MayBeCutOff(target) && !memory.MayBeCutOff(besideTarget));
    memory.MarkWellConnected(target);
    Check("looks back only once from a target in the open", !memory.MayBeCutOff(target));
}
{
    const int Width = 200, Height = 100;
    const float Focal = 100f, Wall = 10f, Sky = 1000f;
    var distances = new float[Width * Height];
    var map = new DepthMap();
    var view = new Viewpoint(Vector3.Zero, Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, new Vector2(Width, Height), new Vector2(Focal));

    // A wall across the whole picture, open to the right of the given column.
    void Build(float wall, int openFrom, float eyeMovement)
    {
        for (var tile = 0; tile < distances.Length; tile++) distances[tile] = tile % Width >= openFrom ? Sky : wall;
        map.Build(distances, view, step: Vector3.Zero, margin: eyeMovement);
    }
    bool HidesAt(float x, float distance) => map.Hides(new Vector3(x, 0f, distance), Vector3.One);

    Build(Wall, openFrom: Width, eyeMovement: 0.3f);
    Check("a wall hides what is behind it", HidesAt(0f, 50f));
    Check("a wall does not hide what is in front of it", !HidesAt(0f, 8f));
    Check("a wall does not hide what sticks out of it", !HidesAt(0f, 10.5f));
    Check("what reaches beyond the picture is not hidden", !HidesAt(49.5f, 50f));

    distances[Height / 2 * Width + Width / 2] = Sky;
    map.Build(distances, view, step: Vector3.Zero, margin: 0f);
    Check("a single gap shows what is behind it", !HidesAt(0f, 50f) && HidesAt(20f, 50f));

    // The box ends five tiles left of the opening.
    Build(Wall, openFrom: 107, eyeMovement: 0f);
    Check("a corner hides what is behind it while the eye rests", HidesAt(0f, 50f));
    Build(Wall, openFrom: 107, eyeMovement: 0.6f);
    Check("a corner shows early what a step would reveal", !HidesAt(0f, 50f));
    Build(wall: 40f, openFrom: 107, eyeMovement: 0.6f);
    Check("a step reveals less behind a distant corner", HidesAt(0f, 50f));
    Build(wall: 0.5f, openFrom: Width, eyeMovement: 0.6f);
    Check("what is held close to the eye hides nothing", !HidesAt(0f, 50f));

    Build(Wall, openFrom: Width, eyeMovement: 0f);
    map.Open(new Vector3(5f, 0f, Wall), new Vector3(1f, 2f, 0.5f));
    Check("a moving door hides nothing", !HidesAt(25f, 50f) && HidesAt(-25f, 50f));
    map.Open(new Vector3(0f, 0f, -20f), Vector3.One);
    Check("a door behind the eye changes nothing", HidesAt(-25f, 50f));
    map.Open(new Vector3(1.5f, 0f, 0f), Vector3.One);
    Check("someone standing beside the eye only opens that side", HidesAt(-25f, 50f));
    map.Open(Vector3.UnitZ, new Vector3(2f));
    Check("a door around the eye leaves nothing hidden", !HidesAt(-25f, 50f));

    // The wall ends behind a pole, which only the next step to the left reveals.
    for (var tile = 0; tile < distances.Length; tile++) distances[tile] = (tile % Width) switch { >= 104 and < 112 => 3f, >= 112 => Sky, _ => Wall };
    map.Build(distances, view, step: Vector3.Zero, margin: 0.3f);
    Check("a pole does not count as the end of what a step reveals", !HidesAt(0f, 50f) && HidesAt(-25f, 50f));

    Build(Wall, openFrom: 107, eyeMovement: 0f);
    map.Build(distances, view, step: new Vector3(0.6f, 0f, 0f), margin: 0.02f);
    Check("a step to the side shows early what it would reveal", !HidesAt(0f, 50f));
    map.Build(distances, view, step: new Vector3(-0.6f, 0f, 0f), margin: 0.02f);
    Check("a step to the other side reveals nothing", HidesAt(0f, 50f));
    Check("the view holds along the step only", map.Covers(new Vector3(-0.5f, 0f, 0f)) && !map.Covers(new Vector3(0.1f, 0f, 0f)) && !map.Covers(new Vector3(-0.7f, 0f, 0f)));

    // A step past any corner, compared with the exact view from the new place.
    const float Step = 0.4f, Front = 59f, Back = 61f;
    foreach (var expected in new[] { false, true }) {
        int wrong = 0, hidden = 0;
        for (var wall = 2f; wall < 40f; wall += 3f)
            for (var openFrom = 60; openFrom < 150; openFrom += 5)
            {
                Build(wall, openFrom, Step);
                if (expected) map.Build(distances, view, step: new Vector3(Step, 0f, 0f), margin: 0.01f);
                var edge = (openFrom - Width / 2) / Focal * wall;
                var slope = (edge - Step) / wall;
                var firstSeen = Step + Math.Min(slope * Front, slope * Back);
                for (var x = -40f; x < 40f; x += 1f)
                {
                    if (!HidesAt(x, 60f)) continue;
                    hidden++;
                    if (x + 1f > firstSeen) wrong++;
                }
            }
        Check($"nothing {(expected ? "an expected" : "a")} step reveals was hidden", wrong == 0 && hidden > 1000);
    }
}

Console.WriteLine(failed == 0 ? "all passed" : $"{failed} failed");
return failed;

namespace BetterPerformance.Pure;

// Detail comes back later and at a higher frame rate than it drops, so it doesn't keep jumping up and down.
public sealed class DetailController
{
    public const int MaxLevel = 4;
    private const float LowerAfterSeconds = 2f;
    private const float RestoreAfterSeconds = 8f;
    private const float RestoreMargin = 1.15f;

    private FrameRate _rate;
    private float _slowFor;
    private float _fastFor;

    public int Level { get; private set; }

    public void Reset()
    {
        Level = 0;
        _rate = default;
        _slowFor = _fastFor = 0f;
    }

    // A cap of 0 means no frame rate limit.
    public bool Observe(float deltaTime, float floorFps, float capFps)
    {
        if (deltaTime <= 0f) return false;
        floorFps = FrameRate.Floor(floorFps, capFps);
        var frame = _rate.Add(deltaTime);
        var fps = _rate.Fps;
        _slowFor = fps < floorFps ? _slowFor + frame : 0f;
        _fastFor = fps > floorFps * RestoreMargin ? _fastFor + frame : 0f;
        if (_slowFor >= LowerAfterSeconds && Level < MaxLevel)
        {
            Level++;
            _slowFor = 0f;
            return true;
        }
        if (_fastFor >= RestoreAfterSeconds && Level > 0)
        {
            Level--;
            _fastFor = 0f;
            return true;
        }
        return false;
    }

    public static float Scale(int level, float lowest) => 1f - (1f - lowest) * level / MaxLevel;
}

public struct FrameRate
{
    // With a frame rate cap the minimum has to stay well below it, or detail would never come back.
    private const float HighestFloorOfCap = 0.8f;
    private const float SmoothingSeconds = 1f;
    private const float LongestCountedFrame = 0.1f;

    private float _frame;

    public readonly float Fps => 1f / _frame;

    public static float Floor(float fps, float capFps) => capFps > 0f ? Math.Min(fps, capFps * HighestFloorOfCap) : fps;

    // Returns the time to count for this frame. One long hitch shouldn't lower the detail.
    public float Add(float deltaTime)
    {
        var frame = Math.Min(deltaTime, LongestCountedFrame);
        _frame = _frame <= 0f ? frame : _frame + (frame - _frame) * Math.Min(1f, frame / SmoothingSeconds);
        return frame;
    }
}

// If the value isn't the one we set, the player changed it in the menu, so keep theirs.
public struct ScaledSetting
{
    private float _base;
    private float _written;
    private bool _active;

    public float Apply(float current, float scale)
    {
        if (!_active || current != _written) _base = current;
        _active = true;
        return _written = _base * scale;
    }

    public float Restore(float current)
    {
        var value = _active && current == _written ? _base : current;
        _active = false;
        return value;
    }
}

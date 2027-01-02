namespace BetterPerformance.Pure;

// Lowers one expensive effect while the frame rate is too low, and puts it back at once if the frame rate doesn't profit.
// The graphics card can't be the limit then, and there is no reliable way to ask Windows whether it is.
public sealed class EffectTrial {
    private const float LowerAfterSeconds = 2f;
    private const float SettleSeconds = 0.5f;
    private const float JudgeSeconds = 1.5f;
    private const float SmallestGain = 1.06f;
    private const float RetryAfterSeconds = 60f;
    private const float RestoreMargin = 1.15f;
    private const float RestoreAfterSeconds = 8f;
    // Below the frame rate that full quality needs, it's only an attempt. A frame rate limit could hide that there is enough.
    private const float ShortestAttemptWait = 30f;
    private const float LongestAttemptWait = 240f;
    // Full quality that lasts this long was no mistake.
    private const float StableSeconds = 30f;

    private enum State { Full, Trying, Lowered, Useless }

    private FrameRate _rate;
    private State _state;
    private float _elapsed;
    private float _streak;
    private int _streakFrames;
    private float _slowFrame;
    private float _gain;
    private float _attemptWait = ShortestAttemptWait;

    public bool Lowered => _state is State.Trying or State.Lowered;

    // Any other change would spoil the comparison.
    public bool Comparing => _state == State.Trying || _state == State.Full && _streak > 0f;

    public void Reset() {
        _rate = default;
        _attemptWait = ShortestAttemptWait;
        Enter(State.Full);
    }

    // For when the effect turns out not to be adjustable.
    public void GiveUp() => Enter(State.Useless);

    // Returns true when Lowered has changed.
    public bool Observe(float deltaTime, float floorFps, float capFps, bool mayRestore) {
        if (deltaTime <= 0f) return false;
        var frame = _rate.Add(deltaTime);
        floorFps = FrameRate.Floor(floorFps, capFps);
        _elapsed += frame;
        switch (_state) {
            case State.Full:
                if (_elapsed >= StableSeconds) _attemptWait = ShortestAttemptWait;
                if (_rate.Fps >= floorFps) {
                    _streak = 0f;
                    return false;
                }
                if (_streak == 0f) _streakFrames = 0;
                _streak += frame;
                _streakFrames++;
                if (_streak < LowerAfterSeconds) return false;
                _slowFrame = _streak / _streakFrames;
                Enter(State.Trying);
                return true;
            case State.Trying:
                if (_elapsed < SettleSeconds) return false;
                _streak += frame;
                _streakFrames++;
                if (_streak < JudgeSeconds) return false;
                _gain = _slowFrame * _streakFrames / _streak;
                var helped = _gain >= SmallestGain;
                Enter(helped ? State.Lowered : State.Useless);
                return !helped;
            case State.Lowered:
                var needed = floorFps * RestoreMargin;
                _streak = mayRestore && _rate.Fps > needed ? _streak + frame : 0f;
                var certain = _rate.Fps > needed * _gain;
                if (_streak < (certain ? RestoreAfterSeconds : _attemptWait)) return false;
                if (!certain) _attemptWait = Math.Min(_attemptWait * 2f, LongestAttemptWait);
                Enter(State.Full);
                return true;
            default:
                if (_elapsed >= RetryAfterSeconds) Enter(State.Full);
                return false;
        }
    }

    private void Enter(State state) {
        _state = state;
        _elapsed = _streak = 0f;
        _streakFrames = 0;
    }
}

namespace BetterPerformance.Pure;

public enum PacerAction
{
    Wait,
    Collect,
    HandBack
}

public sealed class CollectionPacer(long usedBytes, long minimumFreeBytes)
{
    private const int MaxBoost = 3;
    private const float BoostAfterSeconds = 4f;
    private const float GiveUpAfterSeconds = 20f;

    private long _baseline = usedBytes;
    private float _cycleSeconds;

    public bool Collecting { get; private set; }
    public int CompletedCycles { get; private set; }

    public int Boost => Collecting ? Math.Min(MaxBoost, 1 + (int)(_cycleSeconds / BoostAfterSeconds)) : 1;

    public void Reset(long usedBytes)
    {
        _baseline = usedBytes;
        Collecting = false;
        _cycleSeconds = 0f;
    }

    public PacerAction Next(long usedBytes, long freeSystemBytes, long growthBytes, float deltaTime)
    {
        if (freeSystemBytes < minimumFreeBytes) return PacerAction.HandBack;
        if (Collecting)
        {
            _cycleSeconds += deltaTime;
            return _cycleSeconds > GiveUpAfterSeconds ? PacerAction.HandBack : PacerAction.Collect;
        }
        // Unity frees memory lazily, so usage can still drop after a cycle is done.
        if (usedBytes < _baseline) _baseline = usedBytes;
        if (usedBytes - _baseline < growthBytes) return PacerAction.Wait;
        Collecting = true;
        _cycleSeconds = 0f;
        return PacerAction.Collect;
    }

    public void CycleCompleted(long usedBytes)
    {
        CompletedCycles++;
        Reset(usedBytes);
    }
}

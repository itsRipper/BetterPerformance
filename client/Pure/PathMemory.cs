using System.Numerics;

namespace BetterPerformance.Pure;

// The failed path searches of one frame.
public sealed class PathMemory
{
    private readonly List<(Vector3 From, Vector3 To)> _failed = [];
    private readonly List<Vector3> _wellConnected = [];

    public void Clear()
    {
        _failed.Clear();
        _wellConnected.Clear();
    }

    public void RememberFailure(Vector3 from, Vector3 to) => _failed.Add((from, to));

    public bool KnownToFail(Vector3 from, Vector3 to) => _failed.Contains((from, to));

    // A target that could not be reached may lie on a small piece of ground without a way out.
    public bool MayBeCutOff(Vector3 to)
    {
        if (_wellConnected.Contains(to)) return false;
        foreach (var failed in _failed) if (failed.To == to) return true;
        return false;
    }

    public void MarkWellConnected(Vector3 to) => _wellConnected.Add(to);
}

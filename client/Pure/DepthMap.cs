using System.Numerics;
using System.Runtime.Intrinsics;

namespace BetterPerformance.Pure;

// Where the picture was taken from. The axes have length one, size and focal length are in tiles.
internal readonly record struct Viewpoint(Vector3 Eye, Vector3 Right, Vector3 Up, Vector3 Forward, Vector2 Size, Vector2 Focal);

// Farthest visible distance for every small tile of the picture. Whatever lies behind it in all tiles it covers is hidden, and stays hidden
// while the eye moves along the expected step. The step shifts the edges of close things more, always towards the same side.
internal sealed class DepthMap {
    // Things may be looked for this many tiles away, doubled with every entry. What would shift further counts as open.
    private const int Reaches = 5, StepReaches = 7;
    // Neighbouring tiles that are handled together.
    private const int Block = 8;
    private const int Corners = 8;
    private const float NearestCorner = 0.1f;
    // The weapon and the hands move with the view, so they never count as cover.
    private const float NearestCover = 1.2f;

    // Farthest and nearest distance around every tile, and towards the side it shifts to. Only needed while building.
    private sealed class Workspace(int tiles) {
        public readonly int Tiles = tiles;
        public readonly float[] Row = new float[tiles];
        public readonly Vector2[] Shifts = new Vector2[tiles];
        public readonly float[][] Farthest = Create(Reaches, tiles), Nearest = Create(Reaches, tiles);
        public readonly float[][] FarthestAhead = Create(StepReaches, tiles), NearestAhead = Create(StepReaches, tiles);

        private static float[][] Create(int count, int length) => [.. Enumerable.Range(0, count).Select(_ => new float[length])];
    }

    private static readonly Lock Building = new();
    private static Workspace _workspace = new(0);

    private float[] _farthest = [];
    private int _width, _height;
    private Viewpoint _view;
    private Vector3 _step;
    private float _margin;

    // The eye may leave the step by the margin in any direction.
    public void Build(ReadOnlySpan<float> distances, in Viewpoint view, Vector3 step, float margin) {
        (_view, _step, _margin, _width, _height) = (view, step, margin, (int)view.Size.X, (int)view.Size.Y);
        var tiles = _width * _height;
        if (_farthest.Length != tiles) _farthest = new float[tiles];
        lock (Building) {
            if (_workspace.Tiles != tiles) _workspace = new Workspace(tiles);
            LookAround(distances, margin * MathF.Max(view.Focal.X, view.Focal.Y));
            if (step != Vector3.Zero) LookAhead(distances);
        }
    }

    public bool Covers(Vector3 eye) {
        var moved = eye - _view.Eye;
        var along = _step == Vector3.Zero ? 0f : Math.Clamp(Vector3.Dot(moved, _step) / _step.LengthSquared(), 0f, 1f);
        return Vector3.DistanceSquared(moved, _step * along) <= _margin * _margin;
    }

    // Parts of the box outside the picture are unknown, so it does not count as hidden.
    public bool Hides(Vector3 center, Vector3 halfSize) {
        if (!Project(center, halfSize, out var low, out var high, out var nearest)) return false;
        if (low.X < 0f || low.Y < 0f || high.X >= _width || high.Y >= _height) return false;
        int left = (int)low.X, right = (int)high.X;
        var limit = Vector256.Create(nearest);
        for (var y = (int)low.Y; y <= (int)high.Y; y++) {
            var row = _farthest.AsSpan(y * _width + left, right - left + 1);
            while (row.Length >= Vector256<float>.Count) {
                if (Vector256.GreaterThanOrEqualAny(Vector256.Create<float>(row), limit)) return false;
                row = row[Vector256<float>.Count..];
            }
            foreach (var farthest in row) if (farthest >= nearest) return false;
        }
        return true;
    }

    // Something in this box moves, so it hides nothing.
    public void Open(Vector3 center, Vector3 halfSize) {
        if (!Project(center, halfSize, out var low, out var high, out var nearest) && !ProjectFront(center, halfSize, out low, out high)) return;
        int left = Math.Max(0, (int)MathF.Max(low.X, 0f)), right = (int)MathF.Min(high.X, _width - 1);
        int bottom = (int)MathF.Max(low.Y, 0f), top = (int)MathF.Min(high.Y, _height - 1);
        for (var y = bottom; y <= top; y++)
            for (var x = left; x <= right; x++) {
                ref var farthest = ref _farthest[y * _width + x];
                if (farthest >= nearest) farthest = float.PositiveInfinity;
            }
    }

    // The same for a box beside the eye, of which only the part in front counts.
    private bool ProjectFront(Vector3 center, Vector3 halfSize, out Vector2 low, out Vector2 high) {
        (low, high) = (new(float.MaxValue), new(float.MinValue));
        Span<Vector3> corners = stackalloc Vector3[Corners];
        center -= _view.Eye;
        for (var corner = 0; corner < Corners; corner++) {
            var point = center + new Vector3((corner & 1) == 0 ? halfSize.X : -halfSize.X, (corner & 2) == 0 ? halfSize.Y : -halfSize.Y, (corner & 4) == 0 ? halfSize.Z : -halfSize.Z);
            corners[corner] = new(Vector3.Dot(point, _view.Right), Vector3.Dot(point, _view.Up), Vector3.Dot(point, _view.Forward));
        }
        // Between any two corners on different sides of the eye lies one more end of the visible part.
        for (var first = 0; first < Corners; first++)
            for (var second = first; second < Corners; second++) {
                Vector3 front = corners[first], back = corners[second];
                if (front.Z < back.Z) (front, back) = (back, front);
                if (front.Z < NearestCorner) continue;
                if (first != second && back.Z >= NearestCorner) continue;
                var point = first == second ? front : Vector3.Lerp(front, back, (front.Z - NearestCorner) / (front.Z - back.Z));
                var tile = new Vector2(point.X, point.Y) / point.Z * _view.Focal + _view.Size * 0.5f;
                (low, high) = (Vector2.Min(low, tile), Vector2.Max(high, tile));
            }
        return low.X < high.X;
    }

    // The tiles a box covers and the distance of its nearest corner. Fails when it reaches behind the eye.
    private bool Project(Vector3 center, Vector3 halfSize, out Vector2 low, out Vector2 high, out float nearest) {
        var toRight = Vector256.Create(1f, -1f, 1f, -1f, 1f, -1f, 1f, -1f) * halfSize.X;
        var toUp = Vector256.Create(1f, 1f, -1f, -1f, 1f, 1f, -1f, -1f) * halfSize.Y;
        var toFront = Vector256.Create(1f, 1f, 1f, 1f, -1f, -1f, -1f, -1f) * halfSize.Z;
        center -= _view.Eye;
        Vector256<float> Along(Vector3 axis) => Vector256.Create(Vector3.Dot(center, axis)) + toRight * axis.X + toUp * axis.Y + toFront * axis.Z;

        var distance = Along(_view.Forward);
        nearest = Least(distance);
        if (nearest < NearestCorner) {
            low = high = default;
            return false;
        }
        var x = Along(_view.Right) * _view.Focal.X / distance;
        var y = Along(_view.Up) * _view.Focal.Y / distance;
        low = new Vector2(Least(x), Least(y)) + _view.Size * 0.5f;
        high = new Vector2(-Least(-x), -Least(-y)) + _view.Size * 0.5f;
        return true;
    }

    private static float Least(Vector256<float> values) {
        var least = Vector128.Min(values.GetLower(), values.GetUpper());
        least = Vector128.Min(least, Vector128.Shuffle(least, Vector128.Create(2, 3, 0, 1)));
        return MathF.Min(least[0], least[1]);
    }

    private void LookAround(ReadOnlySpan<float> distances, float shift) {
        float[][] farthest = _workspace.Farthest, nearest = _workspace.Nearest;
        WidenByOne<Farther>(distances, farthest[0]);
        WidenByOne<Nearer>(distances, nearest[0]);
        for (var index = 1; index < Reaches; index++) {
            Double<Farther>(farthest[index - 1], farthest[index], reach: 1 << (index - 1));
            Double<Nearer>(nearest[index - 1], nearest[index], reach: 1 << (index - 1));
        }
        for (var tile = 0; tile < _farthest.Length; tile++) _farthest[tile] = Behind(farthest, nearest, tile, distances[tile], shift);
    }

    // What the cover at this tile hides while things one metre away shift by the given number of tiles.
    private static float Behind(float[][] farthest, float[][] nearest, int tile, float distance, float shift) {
        var index = Reach(shift / distance);
        if (index >= farthest.Length) return float.PositiveInfinity;
        // A pole in front of a wall decides how far to look, because it shifts more.
        var closest = nearest[index][tile];
        if (closest <= NearestCover) return float.PositiveInfinity;
        index = Reach(shift / closest);
        return index < farthest.Length ? farthest[index][tile] : float.PositiveInfinity;
    }

    private void LookAhead(ReadOnlySpan<float> distances) {
        var step = new Vector3(Vector3.Dot(_step, _view.Right), Vector3.Dot(_step, _view.Up), Vector3.Dot(_step, _view.Forward));
        float[][] farthest = _workspace.FarthestAhead, nearest = _workspace.NearestAhead;
        _farthest.CopyTo(farthest[0], 0);
        _workspace.Nearest[0].CopyTo(nearest[0], 0);
        for (var y = 0; y < _height; y++)
            for (var x = 0; x < _width; x += Block) _workspace.Shifts[y * _width + x] = Shift(step, x, y);
        for (var index = 1; index < StepReaches; index++) {
            var reach = 1 << (index - 1);
            for (var y = 0; y < _height; y++)
                for (var x = 0; x < _width; x += Block) {
                    var side = Vector2.Normalize(_workspace.Shifts[y * _width + x]) * reach;
                    // The last block of a row overlaps the one before it.
                    var left = Math.Min(x, _width - Block);
                    int tile = y * _width + left, aheadX = left + (int)MathF.Round(side.X), aheadY = y + (int)MathF.Round(side.Y);
                    var far = Vector256.Create<float>(farthest[index - 1].AsSpan(tile));
                    var near = Vector256.Create<float>(nearest[index - 1].AsSpan(tile));
                    if (aheadX >= 0 && aheadY >= 0 && aheadX <= _width - Block && aheadY < _height) {
                        var ahead = aheadY * _width + aheadX;
                        far = Vector256.Max(far, Vector256.Create<float>(farthest[index - 1].AsSpan(ahead)));
                        near = Vector256.Min(near, Vector256.Create<float>(nearest[index - 1].AsSpan(ahead)));
                    }
                    else far = Vector256.Create(float.PositiveInfinity);
                    far.CopyTo(farthest[index], tile);
                    near.CopyTo(nearest[index], tile);
                }
        }
        for (var y = 0; y < _height; y++)
            for (var x = 0; x < _width; x += Block) {
                var shift = _workspace.Shifts[y * _width + x].Length() + Block * 0.5f * MathF.Abs(step.Z);
                for (var tile = y * _width + x; tile < y * _width + Math.Min(x + Block, _width); tile++) _farthest[tile] = Behind(farthest, nearest, tile, distances[tile], shift);
            }
    }

    // How many tiles something one metre away shifts to which side, in the middle of a block.
    private Vector2 Shift(Vector3 step, int x, int y) =>
        new Vector2(step.X, step.Y) * _view.Focal - (new Vector2(x + Block * 0.5f, y + 0.5f) - _view.Size * 0.5f) * step.Z;

    // The first entry that reaches at least this many tiles.
    private static int Reach(float tiles) => tiles <= 1f ? 0 : tiles < int.MaxValue / 2 ? BitOperations.Log2((uint)MathF.Ceiling(tiles) * 2 - 1) : int.MaxValue;

    private interface IChoice {
        static abstract float Unknown { get; }
        static abstract float Of(float a, float b);
        static abstract Vector256<float> Of(Vector256<float> a, Vector256<float> b);
    }

    private readonly struct Farther : IChoice {
        public static float Unknown => float.PositiveInfinity;
        public static float Of(float a, float b) => MathF.Max(a, b);
        public static Vector256<float> Of(Vector256<float> a, Vector256<float> b) => Vector256.Max(a, b);
    }

    private readonly struct Nearer : IChoice {
        public static float Unknown => 0f;
        public static float Of(float a, float b) => MathF.Min(a, b);
        public static Vector256<float> Of(Vector256<float> a, Vector256<float> b) => Vector256.Min(a, b);
    }

    private void WidenByOne<T>(ReadOnlySpan<float> from, float[] to) where T : struct, IChoice {
        var row = _workspace.Row.AsSpan();
        for (var y = 0; y < _height; y++) {
            var line = from.Slice(y * _width, _width);
            Choose<T>(line[..^2], line[2..], line[1..^1], row.Slice(y * _width + 1, _width - 2));
        }
        Array.Fill(to, T.Unknown);
        for (var y = 1; y < _height - 1; y++) {
            int tile = y * _width + 1, length = _width - 2;
            Choose<T>(row.Slice(tile - _width, length), row.Slice(tile + _width, length), row.Slice(tile, length), to.AsSpan(tile, length));
        }
    }

    private void Double<T>(float[] from, float[] to, int reach) where T : struct, IChoice {
        Array.Fill(to, T.Unknown);
        for (var y = reach; y < _height - reach; y++) {
            int below = (y - reach) * _width, above = (y + reach) * _width, length = _width - 2 * reach;
            var row = to.AsSpan(y * _width + reach, length);
            Choose<T>(from.AsSpan(below, length), from.AsSpan(below + 2 * reach, length), from.AsSpan(above, length), row);
            Choose<T>(from.AsSpan(above + 2 * reach, length), row, row, row);
        }
    }

    private static void Choose<T>(ReadOnlySpan<float> a, ReadOnlySpan<float> b, ReadOnlySpan<float> c, Span<float> to) where T : struct, IChoice {
        var index = 0;
        for (; index <= to.Length - Vector256<float>.Count; index += Vector256<float>.Count)
            T.Of(T.Of(Vector256.Create(a[index..]), Vector256.Create(b[index..])), Vector256.Create(c[index..])).CopyTo(to[index..]);
        for (; index < to.Length; index++) to[index] = T.Of(T.Of(a[index], b[index]), c[index]);
    }
}

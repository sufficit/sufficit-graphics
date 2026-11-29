using System.Numerics;
using System.Runtime.CompilerServices;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Clustered forward lighting, built on the CPU: the view frustum is split into <see cref="TilesX"/> x <see cref="TilesY"/>
/// screen tiles and <see cref="Slices"/> exponential depth slices, and every local light (point or spot) is listed in the
/// clusters its bounding sphere touches. The GPU data is one word per cluster (offset of its list &lt;&lt; 8 | light
/// count), cluster index x + X (y + Y slice), followed by the light lists (indices into the local light array). Tiles count
/// from the bottom-left of the view (NDC), and slice s spans depths near * exp(s / k) to near * exp((s + 1) / k), with
/// k = <see cref="SliceScale"/>; the shader uses the same formulas.
/// </summary>
internal sealed class LightClusters
{
    /// <summary>Grid size: screen tiles across, tiles up, depth slices.</summary>
    internal const int TilesX = 16, TilesY = 9, Slices = 24;

    /// <summary>Most lights listed in one cluster (the count has 8 bits); extra lights are dropped in light order.</summary>
    internal const int MaxPerCluster = 255;

    /// <summary>Clusters in the grid.</summary>
    internal const int Count = TilesX * TilesY * Slices;

    private readonly int[] _counts = new int[Count];
    private readonly List<(int Light, int Slice, int X0, int X1, int Y0, int Y1)> _spans = [];
    private uint[] _data = new uint[Count + 256];
    private uint[] _sent = [];
    private int _sentLength = -1;

    /// <summary>Near edge of the first slice, in metres from the camera.</summary>
    internal float Near { get; private set; }

    /// <summary>Slices per unit of ln(depth / near).</summary>
    internal float SliceScale { get; private set; }

    /// <summary>Grid words followed by the light lists.</summary>
    internal ReadOnlySpan<uint> Data => _data.AsSpan(0, Length);

    /// <summary>Words in <see cref="Data"/>.</summary>
    internal int Length { get; private set; }

    /// <summary>
    /// Rebuilds the clusters for a view.
    /// </summary>
    /// <param name="view">Camera view matrix (looks down -Z).</param>
    /// <param name="scaleX">Projection x scale (1 / tan of half the horizontal field of view).</param>
    /// <param name="scaleY">Projection y scale.</param>
    /// <param name="near">Camera near plane.</param>
    /// <param name="far">Camera far plane.</param>
    /// <param name="spheres">World-space bounding sphere of each local light, in light order.</param>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal void Build(Matrix4x4 view, float scaleX, float scaleY, float near, float far, List<(Vector3 Center, float Radius)> spheres)
    {
        Array.Clear(_counts);
        _spans.Clear();
        // The slices end where the farthest light does, so the depth resolution goes where lights are.
        var reach = near * 2;
        for (var i = 0; i < spheres.Count; i++)
        {
            var center = Vector3.Transform(spheres[i].Center, view);
            reach = Math.Max(reach, -center.Z + spheres[i].Radius);
        }
        Near = Math.Max(near, 1e-3f);
        var last = Math.Max(Near * 2, Math.Min(far, reach));
        SliceScale = Slices / MathF.Log(last / Near);
        for (var i = 0; i < spheres.Count; i++)
        {
            var center = Vector3.Transform(spheres[i].Center, view);
            var radius = spheres[i].Radius;
            var depth = -center.Z;
            var (front, back) = (Math.Max(depth - radius, Near), Math.Min(depth + radius, last));
            if (front > back) continue;
            var (s0, s1) = (Slice(front), Slice(back));
            for (var s = s0; s <= s1; s++)
            {
                // The sphere inside this slab lies in a cylinder of radius r around the centre; project its extent at
                // both slab depths (x / d is monotonic in d), with a small margin against rounding in the shader.
                var a = Math.Max(front, Near * MathF.Exp(s / SliceScale));
                var b = Math.Min(back, Near * MathF.Exp((s + 1) / SliceScale));
                var gap = depth < a ? a - depth : depth > b ? depth - b : 0;
                var r = MathF.Sqrt(Math.Max(radius * radius - gap * gap, 0)) * 1.001f + 1e-4f;
                var (x0, x1) = Tiles(center.X - r, center.X + r, a, b, scaleX, TilesX);
                var (y0, y1) = Tiles(center.Y - r, center.Y + r, a, b, scaleY, TilesY);
                if (x0 > x1 || y0 > y1) continue;
                _spans.Add((i, s, x0, x1, y0, y1));
                for (var y = y0; y <= y1; y++)
                    for (var x = x0; x <= x1; x++) _counts[x + TilesX * (y + TilesY * s)]++;
            }
        }
        // Offsets of each list, after the grid.
        var total = Count;
        for (var c = 0; c < Count; c++) total += Math.Min(_counts[c], MaxPerCluster);
        if (_data.Length < total) _data = new uint[Math.Max(total, _data.Length * 2)];
        var offset = (uint)Count;
        for (var c = 0; c < Count; c++)
        {
            _data[c] = offset << 8;
            offset += (uint)Math.Min(_counts[c], MaxPerCluster);
        }
        // Lists in light order: spans were added light by light.
        foreach (var (light, s, x0, x1, y0, y1) in _spans)
            for (var y = y0; y <= y1; y++)
                for (var x = x0; x <= x1; x++)
                {
                    var c = x + TilesX * (y + TilesY * s);
                    var listed = _data[c] & 255;
                    if (listed >= MaxPerCluster) continue;
                    _data[(_data[c] >> 8) + listed] = (uint)light;
                    _data[c]++;
                }
        Length = total;
    }

    /// <summary>
    /// True when <see cref="Data"/> differs from the copy last marked as sent (or <paramref name="force"/>); marks it as sent.
    /// </summary>
    internal bool TakeChanged(bool force)
    {
        var data = Data;
        if (!force && data.SequenceEqual(_sent.AsSpan(0, Math.Max(0, _sentLength)))) return false;
        if (_sent.Length < data.Length) _sent = new uint[Math.Max(data.Length, _sent.Length * 2)];
        data.CopyTo(_sent);
        _sentLength = data.Length;
        return true;
    }

    /// <summary>Empties the grid and forgets the copy last sent, so the next build is sent again.</summary>
    internal void Clear()
    {
        Length = 0;
        _sentLength = -1;
    }

    /// <summary>Slice of a depth (metres from the camera), clamped to the grid.</summary>
    internal int Slice(float depth) => Math.Clamp((int)MathF.Floor(MathF.Log(Math.Max(depth, Near) / Near) * SliceScale), 0, Slices - 1);

    // Tile range covered by [min, max] (view-space x or y) between depths a and b, for a projection scale.
    private static (int First, int Last) Tiles(float min, float max, float a, float b, float scale, int tiles)
    {
        var low = Math.Min(min / a, min / b) * scale;
        var high = Math.Max(max / a, max / b) * scale;
        if (high < -1 || low > 1) return (1, 0);
        var first = (int)MathF.Floor((Math.Max(low, -1) * .5f + .5f) * tiles);
        var last = (int)MathF.Floor((Math.Min(high, 1) * .5f + .5f) * tiles);
        return (Math.Clamp(first, 0, tiles - 1), Math.Clamp(last, 0, tiles - 1));
    }
}

using System.Numerics;
using System.Runtime.InteropServices;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    // Per-frame working storage, kept between frames so steady frames allocate nothing. The builder is not reentrant.
    private readonly List<Node> _visibleLights = [];
    private readonly List<Matrix4x4> _joints = [];
    private readonly List<float> _weights = [];
    private readonly List<uint> _instances = [], _draws = [], _shadowDraws = [], _shadowCounts = [], _reflectionDraws = [];
    private readonly List<Matrix4x4> _passMatrices = [];
    private readonly List<Item> _items = [], _pool = [], _sorted = [], _above = [];
    private readonly List<(int Start, int Count)> _runs = [];
    private readonly List<(Effects.WaterSurface Surface, int Object)> _water = [];
    private readonly Dictionary<Node, (float Base, float Top, float Response)> _plants = new(ReferenceEqualityComparer.Instance);
    private int _pooled;
    private byte[] _packet = new byte[16384];

    // Draw items are recycled: one object per (node, primitive) drawn in the busiest frame so far.
    private Item Rent()
    {
        if (_pooled == _pool.Count) _pool.Add(new Item());
        return _pool[_pooled++];
    }

    // The packet buffer as zeroed 32-bit words; it doubles when a frame needs more.
    private Span<float> Packet(int words)
    {
        var bytes = words * sizeof(float);
        if (_packet.Length < bytes) _packet = new byte[Math.Max(bytes, _packet.Length * 2)];
        var span = MemoryMarshal.Cast<byte, float>(_packet.AsSpan(0, bytes));
        span.Clear();
        return span;
    }

    private static void AddDraw(List<uint> list, uint a, uint b, uint c, uint first, uint count)
    {
        list.Add(a); list.Add(b); list.Add(c); list.Add(first); list.Add(count);
    }
}

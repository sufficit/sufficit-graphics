using System.Numerics;
using System.Runtime.CompilerServices;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    // Nodes flattened parents-first once; world matrices live in an array indexed like _order.
    private Node[] _order = [];
    private int[] _parent = [];
    private Matrix4x4[] _worldArray = [];
    private readonly Dictionary<Node, int> _index = new(ReferenceEqualityComparer.Instance);

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void UpdateWorld()
    {
        if (_order.Length == 0 || _structureVersion != CountNodes()) Flatten();
        for (var i = 0; i < _order.Length; i++)
        {
            var local = Compose(_order[i]);
            _worldArray[i] = _parent[i] < 0 ? local : local * _worldArray[_parent[i]];
        }
    }

    private Matrix4x4 World(Node node) => _worldArray[_index[node]];

    private int _structureVersion = -1;

    // Cheap change detection for added or removed nodes between frames.
    private int CountNodes()
    {
        var count = 0;
        var stack = new Stack<Node>(_scene.Nodes);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            count++;
            foreach (var child in node.Children) stack.Push(child);
        }
        return count;
    }

    private void Flatten()
    {
        var order = new List<Node>();
        var parent = new List<int>();
        _index.Clear();
        foreach (var root in _scene.Nodes)
            foreach (var node in root.Traverse())
            {
                _index[node] = order.Count;
                parent.Add(node.Parent is { } p && _index.TryGetValue(p, out var pi) ? pi : -1);
                order.Add(node);
            }
        _order = [.. order];
        _parent = [.. parent];
        _worldArray = new Matrix4x4[_order.Length];
        _structureVersion = _order.Length;
    }

    // Scale, rotation, translation composed directly (rows of R scaled by S, translation in the last row).
    private static Matrix4x4 Compose(Node node)
    {
        var r = Matrix4x4.CreateFromQuaternion(node.Rotation);
        var s = node.Scale;
        var t = node.Translation;
        return new Matrix4x4(
            r.M11 * s.X, r.M12 * s.X, r.M13 * s.X, 0,
            r.M21 * s.Y, r.M22 * s.Y, r.M23 * s.Y, 0,
            r.M31 * s.Z, r.M32 * s.Z, r.M33 * s.Z, 0,
            t.X, t.Y, t.Z, 1);
    }
}

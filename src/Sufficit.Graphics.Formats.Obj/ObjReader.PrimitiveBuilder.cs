using Sufficit.Graphics.Assets;
using System.Globalization;
using System.Numerics;

namespace Sufficit.Graphics.Formats.Obj;

public sealed partial class ObjReader
{
    private sealed class PrimitiveBuilder
    {
        private readonly Dictionary<(int, int, int), int> _map = [];
        private readonly List<(int P, int T, int N)> _vertices = [];
        private readonly List<uint> _indices = [];
        private ObjReader? _owner;

        public int Vertex(int p, int t, int n, ObjReader owner)
        {
            _owner = owner;
            if (_map.TryGetValue((p, t, n), out var index)) return index;
            index = _vertices.Count;
            _vertices.Add((p, t, n));
            _map[(p, t, n)] = index;
            return index;
        }

        public void Triangle(int a, int b, int c)
        {
            _indices.Add((uint)a); _indices.Add((uint)b); _indices.Add((uint)c);
        }

        public MeshPrimitive Build(bool colors)
        {
            var owner = _owner!;
            var primitive = new MeshPrimitive
            {
                Positions = _vertices.Select(v => owner._positions[v.P]).ToArray(),
                Indices = [.. _indices]
            };
            if (_vertices.All(v => v.N >= 0)) primitive.Normals = _vertices.Select(v => owner._normals[v.N]).ToArray();
            if (_vertices.Any(v => v.T >= 0)) primitive.TexCoords.Add(_vertices.Select(v => v.T >= 0 ? owner._uvs[v.T] : Vector2.Zero).ToArray());
            if (colors) primitive.Colors = _vertices.Select(v => new Vector4(owner._colors[v.P], 1)).ToArray();
            return primitive;
        }
    }
}

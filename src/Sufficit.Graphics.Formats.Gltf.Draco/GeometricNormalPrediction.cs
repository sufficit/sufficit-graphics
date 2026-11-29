// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>
/// Normals predicted from the area-weighted face normals around a vertex, with a flip bit per value
/// (Draco <c>MeshPredictionSchemeGeometricNormalDecoder</c> and <c>...PredictorArea</c>).
/// </summary>
internal sealed class GeometricNormalPrediction(OctahedronTransform transform, MeshPredictionData mesh) : PredictionScheme(transform)
{
    private const long UpperBound = 1 << 29;
    private readonly RAnsBitDecoder _flips = new();
    private PointAttribute? _position;
    private int[] _entryToPoint = [];

    public override bool NeedsPosition => true;

    public override void SetPosition(PointAttribute position) => _position = position;

    public override void DecodePredictionData(DecoderBuffer buffer)
    {
        transform.DecodeTransformData(buffer);
        _flips.Start(buffer);
    }

    public override void ComputeOriginalValues(int[] data, int size, int components, int[] entryToPoint)
    {
        var tools = transform.Tools;
        _entryToPoint = entryToPoint;
        var count = mesh.DataToCorner.Count;
        if (count * components > size) throw new DracoException("Prediction exceeds the attribute values.");
        Span<int> normal = stackalloc int[3];
        Span<int> octahedral = stackalloc int[2];
        for (var id = 0; id < count; id++)
        {
            Predict(mesh.DataToCorner[id], normal);
            tools.CanonicalizeIntegerVector(normal);
            if (_flips.ReadBit())
                for (var i = 0; i < 3; i++) normal[i] = -normal[i];
            tools.IntegerVectorToQuantizedOctahedralCoords(normal, out octahedral[0], out octahedral[1]);
            transform.ComputeOriginalValue(octahedral, data.AsSpan(2 * id, 2), data.AsSpan(2 * id, 2));
        }
    }

    private (long X, long Y, long Z) PositionAt(int corner)
    {
        var entry = mesh.VertexToData[mesh.Table.Vertex(corner)];
        var position = _position!;
        var value = position.ValueIndex(_entryToPoint[entry]) * 3;
        var portable = position.Portable!;
        return (portable[value], portable[value + 1], portable[value + 2]);
    }

    private void Predict(int corner, Span<int> prediction)
    {
        var table = mesh.Table;
        var center = PositionAt(corner);
        long nx = 0, ny = 0, nz = 0;
        // Corners around the vertex: swing left, then right from the start (Draco VertexCornersIterator).
        var c = corner;
        var left = true;
        while (c >= 0)
        {
            var next = PositionAt(table.Next(c));
            var previous = PositionAt(table.Previous(c));
            long ax = next.X - center.X, ay = next.Y - center.Y, az = next.Z - center.Z;
            long bx = previous.X - center.X, by = previous.Y - center.Y, bz = previous.Z - center.Z;
            nx += ay * bz - az * by;
            ny += az * bx - ax * bz;
            nz += ax * by - ay * bx;
            if (left)
            {
                c = table.SwingLeft(c);
                if (c < 0)
                {
                    c = table.SwingRight(corner);
                    left = false;
                }
                else if (c == corner) c = -1;
            }
            else c = table.SwingRight(c);
        }
        var sum = AbsSum(nx, ny, nz);
        if (sum > UpperBound)
        {
            var quotient = sum / UpperBound;
            nx /= quotient;
            ny /= quotient;
            nz /= quotient;
        }
        prediction[0] = (int)nx;
        prediction[1] = (int)ny;
        prediction[2] = (int)nz;
    }

    private static long AbsSum(long x, long y, long z)
    {
        long result = 0;
        foreach (var value in (ReadOnlySpan<long>)[x, y, z])
        {
            var next = Math.Abs(value);
            if (result > long.MaxValue - next) return long.MaxValue;
            result += next;
        }
        return result;
    }
}

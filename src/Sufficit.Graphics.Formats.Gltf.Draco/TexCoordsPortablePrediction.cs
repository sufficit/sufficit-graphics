// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>
/// Texture coordinates predicted from the triangle shape in integer positions
/// (Draco <c>MeshPredictionSchemeTexCoordsPortableDecoder</c> and its predictor).
/// </summary>
internal sealed class TexCoordsPortablePrediction(PredictionTransform transform, MeshPredictionData mesh) : PredictionScheme(transform)
{
    private readonly List<bool> _orientations = [];
    private PointAttribute? _position;
    private int[] _entryToPoint = [];
    private int _maxPredicted = -1;
    private readonly int[] _predicted = new int[2];

    public override bool NeedsPosition => true;

    public override void SetPosition(PointAttribute position) => _position = position;

    public override void SetMaxPredictedValues(int count) => _maxPredicted = count;

    public override void DecodePredictionData(DecoderBuffer buffer)
    {
        var count = buffer.ReadInt32();
        if (count < 0 || _maxPredicted != -1 && count > _maxPredicted) throw new DracoException("Invalid texture coordinate orientation count.");
        var decoder = new RAnsBitDecoder();
        decoder.Start(buffer);
        var last = true;
        for (var i = 0; i < count; i++)
        {
            if (!decoder.ReadBit()) last = !last;
            _orientations.Add(last);
        }
        base.DecodePredictionData(buffer);
    }

    public override void ComputeOriginalValues(int[] data, int size, int components, int[] entryToPoint)
    {
        if (components != 2) throw new DracoException("Texture coordinate prediction needs two components.");
        _entryToPoint = entryToPoint;
        Transform.Init(components);
        var count = mesh.DataToCorner.Count;
        if (count * components > size) throw new DracoException("Prediction exceeds the attribute values.");
        for (var p = 0; p < count; p++)
        {
            Predict(mesh.DataToCorner[p], data, p);
            Transform.ComputeOriginalValue(_predicted, data.AsSpan(2 * p, 2), data.AsSpan(2 * p, 2));
        }
    }

    private (long X, long Y, long Z) Position(int entry)
    {
        var position = _position!;
        var value = position.ValueIndex(_entryToPoint[entry]) * 3;
        var portable = position.Portable!;
        return (portable[value], portable[value + 1], portable[value + 2]);
    }

    private void Predict(int corner, int[] data, int dataId)
    {
        var table = mesh.Table;
        var nextData = mesh.VertexToData[table.Vertex(table.Next(corner))];
        var previousData = mesh.VertexToData[table.Vertex(table.Previous(corner))];
        if (previousData < dataId && nextData < dataId)
        {
            long nu = data[2 * nextData], nv = data[2 * nextData + 1];
            long pu = data[2 * previousData], pv = data[2 * previousData + 1];
            if (pu == nu && pv == nv)
            {
                (_predicted[0], _predicted[1]) = ((int)pu, (int)pv);
                return;
            }
            var tip = Position(dataId);
            var next = Position(nextData);
            var previous = Position(previousData);
            (long X, long Y, long Z) pn = (previous.X - next.X, previous.Y - next.Y, previous.Z - next.Z);
            var pnNorm = (ulong)(pn.X * pn.X + pn.Y * pn.Y + pn.Z * pn.Z);
            if (pnNorm != 0)
            {
                (long X, long Y, long Z) cn = (tip.X - next.X, tip.Y - next.Y, tip.Z - next.Z);
                var cnDotPn = pn.X * cn.X + pn.Y * cn.Y + pn.Z * cn.Z;
                long pnU = pu - nu, pnV = pv - nv;
                if ((ulong)Math.Max(Math.Abs(nu), Math.Abs(nv)) > (ulong)long.MaxValue / pnNorm) throw Overflow();
                var pnUvMax = Math.Max(Math.Abs(pnU), Math.Abs(pnV));
                if (Math.Abs(cnDotPn) > long.MaxValue / pnUvMax) throw Overflow();
                var xu = (long)((ulong)nu * pnNorm + (ulong)pnU * (ulong)cnDotPn);
                var xv = (long)((ulong)nv * pnNorm + (ulong)pnV * (ulong)cnDotPn);
                var pnMax = Math.Max(Math.Max(Math.Abs(pn.X), Math.Abs(pn.Y)), Math.Abs(pn.Z));
                if (Math.Abs(cnDotPn) > long.MaxValue / pnMax) throw Overflow();
                var divisor = (long)pnNorm;
                (long X, long Y, long Z) x = (next.X + cnDotPn * pn.X / divisor, next.Y + cnDotPn * pn.Y / divisor, next.Z + cnDotPn * pn.Z / divisor);
                (long X, long Y, long Z) cx = (tip.X - x.X, tip.Y - x.Y, tip.Z - x.Z);
                var cxNorm = (ulong)(cx.X * cx.X + cx.Y * cx.Y + cx.Z * cx.Z);
                var norm = (long)IntSqrt(cxNorm * pnNorm);
                long cxU = pnV * norm, cxV = -pnU * norm;
                if (_orientations.Count == 0) throw new DracoException("Texture coordinate orientations exhausted.");
                var orientation = _orientations[^1];
                _orientations.RemoveAt(_orientations.Count - 1);
                long u, v;
                if (orientation)
                {
                    u = (long)((ulong)xu + (ulong)cxU) / divisor;
                    v = (long)((ulong)xv + (ulong)cxV) / divisor;
                }
                else
                {
                    u = (long)((ulong)xu - (ulong)cxU) / divisor;
                    v = (long)((ulong)xv - (ulong)cxV) / divisor;
                }
                (_predicted[0], _predicted[1]) = ((int)u, (int)v);
                return;
            }
        }

        var offset = 0;
        if (previousData < dataId) offset = previousData * 2;
        if (nextData < dataId) offset = nextData * 2;
        else if (dataId > 0) offset = (dataId - 1) * 2;
        else
        {
            (_predicted[0], _predicted[1]) = (0, 0);
            return;
        }
        (_predicted[0], _predicted[1]) = (data[offset], data[offset + 1]);
    }

    private static DracoException Overflow() => new("Texture coordinate prediction overflow.");

    /// <summary>Integer square root, rounded down (Draco <c>IntSqrt</c>).</summary>
    private static ulong IntSqrt(ulong number)
    {
        if (number == 0) return 0;
        ulong act = number, root = 1;
        while (act >= 2)
        {
            root *= 2;
            act /= 4;
        }
        do root = (root + number / root) / 2;
        while (root * root > number);
        return root;
    }
}

// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
using System.Numerics;

namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Octahedral normal corrections in a canonical rotation (Draco <c>PredictionSchemeNormalOctahedronCanonicalizedDecodingTransform</c>).</summary>
internal sealed class OctahedronTransform : PredictionTransform
{
    private OctahedronToolBox? _tools;

    public override bool AreCorrectionsPositive => true;

    public override int QuantizationBits => Tools.QuantizationBits;

    public OctahedronToolBox Tools => _tools ?? throw new DracoException("Octahedron transform data was not decoded.");

    public override void DecodeTransformData(DecoderBuffer buffer)
    {
        var maxQuantized = buffer.ReadInt32();
        buffer.ReadInt32(); // Centre value, implied by the maximum.
        if (maxQuantized <= 0 || maxQuantized % 2 == 0) throw new DracoException("Invalid octahedron transform maximum.");
        _tools = new OctahedronToolBox(BitOperations.Log2((uint)maxQuantized) + 1);
    }

    public override void ComputeOriginalValue(ReadOnlySpan<int> predicted, ReadOnlySpan<int> corrections, Span<int> output)
    {
        var tools = Tools;
        var center = tools.CenterValue;
        int px = predicted[0] - center, py = predicted[1] - center;
        int cx = corrections[0], cy = corrections[1];
        var inDiamond = tools.IsInDiamond(px, py);
        if (!inDiamond) tools.InvertDiamond(ref px, ref py);
        var bottomLeft = px == 0 && py == 0 || px < 0 && py <= 0;
        var rotation = RotationCount(px, py);
        if (!bottomLeft) (px, py) = Rotate(px, py, rotation);
        var ox = tools.ModMax((int)((uint)px + (uint)cx));
        var oy = tools.ModMax((int)((uint)py + (uint)cy));
        if (!bottomLeft) (ox, oy) = Rotate(ox, oy, (4 - rotation) % 4);
        if (!inDiamond) tools.InvertDiamond(ref ox, ref oy);
        output[0] = ox + center;
        output[1] = oy + center;
    }

    private static int RotationCount(int x, int y)
    {
        if (x == 0) return y == 0 ? 0 : y > 0 ? 3 : 1;
        if (x > 0) return y >= 0 ? 2 : 1;
        return y <= 0 ? 0 : 3;
    }

    private static (int, int) Rotate(int x, int y, int count) => count switch
    {
        1 => (y, -x),
        2 => (-x, -y),
        3 => (-y, x),
        _ => (x, y)
    };
}

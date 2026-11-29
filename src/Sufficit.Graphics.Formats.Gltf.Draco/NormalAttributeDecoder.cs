// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Unit vectors stored as two octahedral coordinates (Draco <c>SequentialNormalAttributeDecoder</c>).</summary>
internal sealed class NormalAttributeDecoder : IntegerAttributeDecoder
{
    private const int TransformOctahedron = 2, TransformOctahedronCanonicalized = 3;
    private int _bits;

    protected override int ValueComponents => 2;

    public override void Init(MeshDecoder owner, int attributeId)
    {
        base.Init(owner, attributeId);
        if (Attribute.Components != 3 || Attribute.DataType != DracoDataType.Float32)
            throw new DracoException("Octahedral normals must be three 32-bit floats.");
    }

    protected override PredictionTransform CreateTransform(int type) => type switch
    {
        TransformOctahedronCanonicalized => new OctahedronTransform(),
        TransformOctahedron => throw new DracoException("The legacy octahedron prediction transform is not supported."),
        _ => throw new DracoException($"Prediction transform {type} is not valid for normals.")
    };

    public override void DecodeTransformData(DecoderBuffer buffer) => _bits = buffer.ReadByte();

    public override void Transform()
    {
        var tools = new OctahedronToolBox(_bits);
        var portable = Attribute.Portable!;
        var values = new float[portable.Length / 2 * 3];
        for (var i = 0; i < portable.Length / 2; i++)
        {
            var v = tools.ToUnitVector(portable[2 * i], portable[2 * i + 1]);
            values[3 * i] = v.X;
            values[3 * i + 1] = v.Y;
            values[3 * i + 2] = v.Z;
        }
        Attribute.Values = values;
    }
}

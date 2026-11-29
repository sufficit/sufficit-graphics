// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Quantized floats (Draco <c>SequentialQuantizationAttributeDecoder</c>, <c>AttributeQuantizationTransform</c>).</summary>
internal sealed class QuantizationAttributeDecoder : IntegerAttributeDecoder
{
    private float[] _minimum = [];
    private float _range;
    private int _bits;

    public override void Init(MeshDecoder owner, int attributeId)
    {
        base.Init(owner, attributeId);
        if (Attribute.DataType != DracoDataType.Float32) throw new DracoException("Quantized attributes must be 32-bit floats.");
    }

    public override void DecodeTransformData(DecoderBuffer buffer)
    {
        _minimum = new float[Attribute.Components];
        for (var i = 0; i < _minimum.Length; i++) _minimum[i] = buffer.ReadSingle();
        _range = buffer.ReadSingle();
        _bits = buffer.ReadByte();
        if (_bits is < 1 or > 30) throw new DracoException($"Invalid quantization bits {_bits}.");
    }

    public override void Transform()
    {
        var portable = Attribute.Portable!;
        var components = Attribute.Components;
        var delta = _range / ((1 << _bits) - 1);
        var values = new float[portable.Length];
        for (var i = 0; i < values.Length; i++) values[i] = portable[i] * delta + _minimum[i % components];
        Attribute.Values = values;
    }
}

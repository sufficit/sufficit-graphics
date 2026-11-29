// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>
/// One attribute decoder of the bitstream: a point order shared by several attributes, each with its own sequential
/// decoder (Draco <c>SequentialAttributeDecodersController</c> and <c>AttributesDecoder</c>).
/// </summary>
internal sealed class AttributesController(PointSequencer sequencer)
{
    private const int GenericDecoder = 0, IntegerDecoder = 1, QuantizationDecoder = 2, NormalDecoder = 3;
    private const int NamedAttributeTypes = 9;
    private readonly List<AttributeDecoder> _decoders = [];

    public List<int> AttributeIds { get; } = [];

    public void DecodeDescriptors(MeshDecoder owner, DecoderBuffer buffer)
    {
        var count = buffer.ReadVarUInt32();
        if (count == 0 || count > 5L * buffer.Remaining) throw new DracoException("Invalid attribute count.");
        for (uint i = 0; i < count; i++)
        {
            var type = buffer.ReadByte();
            var dataType = buffer.ReadByte();
            var components = buffer.ReadByte();
            var normalized = buffer.ReadByte();
            if (type >= NamedAttributeTypes) throw new DracoException($"Unknown attribute type {type}.");
            if (dataType is 0 or > (byte)DracoDataType.Bool) throw new DracoException($"Unknown attribute data type {dataType}.");
            if (components == 0) throw new DracoException("Attribute without components.");
            var uniqueId = buffer.ReadVarUInt32();
            owner.Mesh.Attributes.Add(new PointAttribute(type, (DracoDataType)dataType, components, normalized > 0, (int)uniqueId));
            AttributeIds.Add(owner.Mesh.Attributes.Count - 1);
        }
        foreach (var id in AttributeIds)
        {
            var kind = buffer.ReadByte();
            AttributeDecoder decoder = kind switch
            {
                GenericDecoder => new AttributeDecoder(),
                IntegerDecoder => new IntegerAttributeDecoder(),
                QuantizationDecoder => new QuantizationAttributeDecoder(),
                NormalDecoder => new NormalAttributeDecoder(),
                _ => throw new DracoException($"Unknown sequential attribute decoder {kind}.")
            };
            decoder.Init(owner, id);
            _decoders.Add(decoder);
        }
    }

    public void DecodeAttributes(DecoderBuffer buffer)
    {
        var pointIds = sequencer.GenerateSequence().ToArray();
        foreach (var decoder in _decoders) sequencer.UpdatePointToValueMapping(decoder.Attribute);
        foreach (var decoder in _decoders) decoder.DecodePortable(pointIds, buffer);
        foreach (var decoder in _decoders) decoder.DecodeTransformData(buffer);
        foreach (var decoder in _decoders) decoder.Transform();
    }
}

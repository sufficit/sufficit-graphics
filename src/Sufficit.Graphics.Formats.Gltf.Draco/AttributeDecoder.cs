// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
using System.Buffers.Binary;

namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Raw attribute values copied from the bitstream (Draco <c>SequentialAttributeDecoder</c>).</summary>
internal class AttributeDecoder
{
    protected MeshDecoder Owner { get; private set; } = null!;
    public PointAttribute Attribute { get; private set; } = null!;
    protected int AttributeId { get; private set; }

    public virtual void Init(MeshDecoder owner, int attributeId)
    {
        Owner = owner;
        AttributeId = attributeId;
        Attribute = owner.Mesh.Attributes[attributeId];
    }

    public virtual void DecodePortable(int[] pointIds, DecoderBuffer buffer)
    {
        var size = PointAttribute.Size(Attribute.DataType);
        var components = Attribute.Components;
        var values = new float[pointIds.Length * components];
        var bytes = buffer.ReadBytes(checked(values.Length * size));
        for (var i = 0; i < values.Length; i++) values[i] = ToFloat(bytes.Slice(i * size, size), Attribute.DataType);
        Attribute.Values = values;
    }

    public virtual void DecodeTransformData(DecoderBuffer buffer) { }

    public virtual void Transform() { }

    private static float ToFloat(ReadOnlySpan<byte> data, DracoDataType type) => type switch
    {
        DracoDataType.Int8 => (sbyte)data[0],
        DracoDataType.UInt8 or DracoDataType.Bool => data[0],
        DracoDataType.Int16 => BinaryPrimitives.ReadInt16LittleEndian(data),
        DracoDataType.UInt16 => BinaryPrimitives.ReadUInt16LittleEndian(data),
        DracoDataType.Int32 => BinaryPrimitives.ReadInt32LittleEndian(data),
        DracoDataType.UInt32 => BinaryPrimitives.ReadUInt32LittleEndian(data),
        DracoDataType.Int64 => BinaryPrimitives.ReadInt64LittleEndian(data),
        DracoDataType.UInt64 => BinaryPrimitives.ReadUInt64LittleEndian(data),
        DracoDataType.Float32 => BinaryPrimitives.ReadSingleLittleEndian(data),
        DracoDataType.Float64 => (float)BinaryPrimitives.ReadDoubleLittleEndian(data),
        _ => throw new DracoException($"Invalid Draco data type {(int)type}.")
    };
}

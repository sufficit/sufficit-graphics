// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Entropy-coded integers with an optional prediction scheme (Draco <c>SequentialIntegerAttributeDecoder</c>).</summary>
internal class IntegerAttributeDecoder : AttributeDecoder
{
    private const int PredictionNone = -2, TransformWrap = 1;
    private PredictionScheme? _prediction;

    /// <summary>Integers per value in the portable form.</summary>
    protected virtual int ValueComponents => Attribute.Components;

    protected virtual PredictionTransform CreateTransform(int type) => type == TransformWrap
        ? new WrapTransform()
        : throw new DracoException($"Prediction transform {type} is not valid for integer attributes.");

    public override void DecodePortable(int[] pointIds, DecoderBuffer buffer)
    {
        int method = buffer.ReadSByte();
        if (method is < PredictionNone or > 6) throw new DracoException($"Unknown prediction scheme {method}.");
        if (method != PredictionNone)
        {
            int transformType = buffer.ReadSByte();
            if (transformType is < -1 or > 3) throw new DracoException($"Unknown prediction transform {transformType}.");
            _prediction = PredictionFactory.Create(method, CreateTransform(transformType), Owner, AttributeId);
            if (_prediction.NeedsPosition)
            {
                var position = Owner.PortableAttribute(Owner.Mesh.NamedAttribute(PointAttribute.Position))
                    ?? throw new DracoException("The prediction needs quantized positions decoded first.");
                if (position.PortableComponents != 3) throw new DracoException("The prediction needs 3-component positions.");
                _prediction.SetPosition(position);
            }
        }
        DecodeIntegerValues(pointIds, buffer);
    }

    private void DecodeIntegerValues(int[] pointIds, DecoderBuffer buffer)
    {
        var components = ValueComponents;
        if (components <= 0) throw new DracoException("Attribute without components.");
        var count = checked(pointIds.Length * components);
        var data = new int[count];
        if (buffer.ReadByte() > 0) SymbolDecoding.Decode(count, components, buffer, MemoryMarshal.Cast<int, uint>(data.AsSpan()));
        else
        {
            var size = buffer.ReadByte();
            if (size is 0 or > 4) throw new DracoException($"Invalid raw integer size {size}.");
            var bytes = buffer.ReadBytes(checked(count * size));
            for (var i = 0; i < count; i++)
            {
                var value = 0;
                for (var b = 0; b < size; b++) value |= bytes[i * size + b] << (8 * b);
                data[i] = size == 4 ? BinaryPrimitives.ReadInt32LittleEndian(bytes[(i * 4)..]) : value;
            }
        }
        if (count > 0 && (_prediction is null || !_prediction.AreCorrectionsPositive))
            for (var i = 0; i < count; i++) data[i] = SymbolDecoding.ToSigned((uint)data[i]);
        if (_prediction is not null)
        {
            _prediction.SetMaxPredictedValues(count);
            _prediction.DecodePredictionData(buffer);
            if (count > 0) _prediction.ComputeOriginalValues(data, count, components, pointIds);
        }
        Attribute.Portable = data;
        Attribute.PortableComponents = components;
    }

    public override void Transform()
    {
        var portable = Attribute.Portable!;
        var values = new float[portable.Length];
        for (var i = 0; i < values.Length; i++)
            values[i] = Attribute.DataType switch
            {
                DracoDataType.UInt8 => (byte)portable[i],
                DracoDataType.Int8 => (sbyte)portable[i],
                DracoDataType.UInt16 => (ushort)portable[i],
                DracoDataType.Int16 => (short)portable[i],
                DracoDataType.UInt32 => (uint)portable[i],
                DracoDataType.Int32 => portable[i],
                _ => throw new DracoException($"Integer attribute decoder cannot store data type {Attribute.DataType}.")
            };
        Attribute.Values = values;
    }
}

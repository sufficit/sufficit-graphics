using System.Buffers.Binary;
using System.Numerics;
using System.Text.Json;

namespace Sufficit.Graphics.Formats.Gltf;

public sealed partial class GltfReader
{
    private static int ComponentCount(string type) => type switch
    {
        "SCALAR" => 1, "VEC2" => 2, "VEC3" => 3, "VEC4" => 4, "MAT2" => 4, "MAT3" => 9, "MAT4" => 16,
        _ => throw new GltfException($"Unknown accessor type '{type}'.")
    };

    private static int ComponentSize(int componentType) => componentType switch
    {
        5120 or 5121 => 1, 5122 or 5123 => 2, 5125 or 5126 => 4,
        _ => throw new GltfException($"Unknown accessor componentType {componentType}.")
    };

    private static float ReadComponent(ReadOnlySpan<byte> data, int componentType, bool normalized) => componentType switch
    {
        5126 => BinaryPrimitives.ReadSingleLittleEndian(data),
        5120 => normalized ? Math.Max((sbyte)data[0] / 127f, -1f) : (sbyte)data[0],
        5121 => normalized ? data[0] / 255f : data[0],
        5122 => normalized ? Math.Max(BinaryPrimitives.ReadInt16LittleEndian(data) / 32767f, -1f) : BinaryPrimitives.ReadInt16LittleEndian(data),
        5123 => normalized ? BinaryPrimitives.ReadUInt16LittleEndian(data) / 65535f : BinaryPrimitives.ReadUInt16LittleEndian(data),
        5125 => BinaryPrimitives.ReadUInt32LittleEndian(data),
        _ => throw new GltfException($"Unknown accessor componentType {componentType}.")
    };

    private static uint ReadIndex(ReadOnlySpan<byte> data, int componentType) => componentType switch
    {
        5121 => data[0],
        5123 => BinaryPrimitives.ReadUInt16LittleEndian(data),
        5125 => BinaryPrimitives.ReadUInt32LittleEndian(data),
        _ => throw new GltfException($"componentType {componentType} is not valid for indices.")
    };

    /// <summary>Reads an accessor as flattened floats, applying normalisation and sparse substitution.</summary>
    private float[] ReadAccessor(int index, out int components)
    {
        var accessor = Item("accessors", index);
        var count = Required(accessor, "count").GetInt32();
        components = ComponentCount(Required(accessor, "type").GetString()!);
        if (_decodedAccessors.TryGetValue(index, out var decoded)) return decoded;
        var componentType = Required(accessor, "componentType").GetInt32();
        var normalized = accessor.TryGetProperty("normalized", out var n) && n.GetBoolean();
        var size = ComponentSize(componentType);
        var result = new float[count * components];

        if (accessor.TryGetProperty("bufferView", out var viewIndex))
        {
            var view = BufferView(viewIndex.GetInt32(), out var stride);
            var offset = Int(accessor, "byteOffset", 0);
            var elementSize = size * components;
            if (stride == 0) stride = elementSize;
            if (count > 0 && offset + (count - 1) * stride + elementSize > view.Length)
                throw new GltfException($"accessors[{index}] exceeds its bufferView.");
            var span = view.Span;
            for (var e = 0; e < count; e++)
            {
                var start = offset + e * stride;
                for (var c = 0; c < components; c++)
                    result[e * components + c] = ReadComponent(span[(start + c * size)..], componentType, normalized);
            }
        }

        if (accessor.TryGetProperty("sparse", out var sparse))
        {
            var sparseCount = Required(sparse, "count").GetInt32();
            var indices = Required(sparse, "indices");
            var values = Required(sparse, "values");
            var indexType = Required(indices, "componentType").GetInt32();
            var indexView = BufferView(Required(indices, "bufferView").GetInt32(), out _).Span[Int(indices, "byteOffset", 0)..];
            var valueView = BufferView(Required(values, "bufferView").GetInt32(), out _).Span[Int(values, "byteOffset", 0)..];
            var indexSize = ComponentSize(indexType);
            for (var s = 0; s < sparseCount; s++)
            {
                var target = (int)ReadIndex(indexView[(s * indexSize)..], indexType);
                if (target >= count) throw new GltfException($"Sparse index {target} exceeds accessors[{index}].count.");
                for (var c = 0; c < components; c++)
                    result[target * components + c] = ReadComponent(valueView[((s * components + c) * size)..], componentType, normalized);
            }
        }
        return result;
    }

    private uint[] ReadIndices(int index)
    {
        if (_decodedIndices.TryGetValue(index, out var decoded)) return decoded;
        var accessor = Item("accessors", index);
        var componentType = Required(accessor, "componentType").GetInt32();
        if (componentType is not (5121 or 5123 or 5125) || accessor.TryGetProperty("sparse", out _))
            return ReadAccessor(index, out _).Select(f => (uint)f).ToArray();
        var count = Required(accessor, "count").GetInt32();
        var view = BufferView(Required(accessor, "bufferView").GetInt32(), out var stride);
        var size = ComponentSize(componentType);
        if (stride == 0) stride = size;
        var offset = Int(accessor, "byteOffset", 0);
        if (count > 0 && offset + (count - 1) * stride + size > view.Length) throw new GltfException($"accessors[{index}] exceeds its bufferView.");
        var result = new uint[count];
        var span = view.Span;
        for (var i = 0; i < count; i++) result[i] = ReadIndex(span[(offset + i * stride)..], componentType);
        return result;
    }

    private Vector2[] ReadVector2(int index)
    {
        var data = ReadAccessor(index, out var c);
        Expect(index, c, 2);
        var result = new Vector2[data.Length / 2];
        for (var i = 0; i < result.Length; i++) result[i] = new Vector2(data[2 * i], data[2 * i + 1]);
        return result;
    }

    private Vector3[] ReadVector3(int index)
    {
        var data = ReadAccessor(index, out var c);
        Expect(index, c, 3);
        var result = new Vector3[data.Length / 3];
        for (var i = 0; i < result.Length; i++) result[i] = new Vector3(data[3 * i], data[3 * i + 1], data[3 * i + 2]);
        return result;
    }

    private Vector4[] ReadVector4(int index, float defaultW = 1)
    {
        var data = ReadAccessor(index, out var c);
        if (c is not (3 or 4)) throw new GltfException($"accessors[{index}] has {c} components; expected 3 or 4.");
        var result = new Vector4[data.Length / c];
        for (var i = 0; i < result.Length; i++)
            result[i] = new Vector4(data[c * i], data[c * i + 1], data[c * i + 2], c == 4 ? data[c * i + 3] : defaultW);
        return result;
    }

    private Matrix4x4[] ReadMatrices(int index)
    {
        var data = ReadAccessor(index, out var c);
        Expect(index, c, 16);
        var result = new Matrix4x4[data.Length / 16];
        for (var i = 0; i < result.Length; i++) result[i] = ToMatrix(data.AsSpan(16 * i, 16));
        return result;
    }

    // glTF stores column-major arrays; element order matches System.Numerics row-vector fields.
    internal static Matrix4x4 ToMatrix(ReadOnlySpan<float> m) => new(
        m[0], m[1], m[2], m[3], m[4], m[5], m[6], m[7], m[8], m[9], m[10], m[11], m[12], m[13], m[14], m[15]);

    private static void Expect(int index, int actual, int expected)
    {
        if (actual != expected) throw new GltfException($"accessors[{index}] has {actual} components; expected {expected}.");
    }

    private static int? Index(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetInt32() : null;
}

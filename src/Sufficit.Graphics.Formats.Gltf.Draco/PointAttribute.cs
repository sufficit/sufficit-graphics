// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>One decoded attribute: its values in decoding order and the point-to-value mapping.</summary>
internal sealed class PointAttribute
{
    public const int Position = 0, Normal = 1, Color = 2, TexCoord = 3, Generic = 4;

    public PointAttribute(int type, DracoDataType dataType, int components, bool normalized, int uniqueId)
    {
        Type = type;
        DataType = dataType;
        Components = components;
        Normalized = normalized;
        UniqueId = uniqueId;
    }

    public int Type { get; }
    public DracoDataType DataType { get; }
    public int Components { get; }
    public bool Normalized { get; }
    public int UniqueId { get; }

    /// <summary>Point to value index; null is the identity mapping.</summary>
    public int[]? PointToValue { get; set; }

    /// <summary>Final values (<see cref="Components"/> per value) after the attribute transforms.</summary>
    public float[] Values { get; set; } = [];

    /// <summary>Integer values before dequantization or octahedral decoding, when the decoder has them.</summary>
    public int[]? Portable { get; set; }

    /// <summary>Components per portable value (2 for octahedral normals).</summary>
    public int PortableComponents { get; set; }

    public int ValueIndex(int point) => PointToValue is { } map ? map[point] : point;

    public static int Size(DracoDataType type) => type switch
    {
        DracoDataType.Int8 or DracoDataType.UInt8 or DracoDataType.Bool => 1,
        DracoDataType.Int16 or DracoDataType.UInt16 => 2,
        DracoDataType.Int32 or DracoDataType.UInt32 or DracoDataType.Float32 => 4,
        DracoDataType.Int64 or DracoDataType.UInt64 or DracoDataType.Float64 => 8,
        _ => throw new DracoException($"Invalid Draco data type {(int)type}.")
    };
}

/// <summary>Draco attribute data types.</summary>
internal enum DracoDataType
{
    Invalid, Int8, UInt8, Int16, UInt16, Int32, UInt32, Int64, UInt64, Float32, Float64, Bool
}

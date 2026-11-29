namespace Sufficit.Graphics.Formats.Gltf;

/// <summary>
/// One decoded Draco attribute: <see cref="Components"/> values per vertex. Floats are final values; integer attributes
/// (joints, colours) keep their integer value, and the reader normalises them when the glTF accessor says so.
/// </summary>
public sealed class DracoDecodedAttribute
{
    /// <summary>Creates a decoded attribute.</summary>
    public DracoDecodedAttribute(float[] values, int components, bool isInteger)
    {
        Values = values;
        Components = components;
        IsInteger = isInteger;
    }

    /// <summary>Vertex-major values.</summary>
    public float[] Values { get; }

    /// <summary>Values per vertex.</summary>
    public int Components { get; }

    /// <summary>True for integer attributes, whose values are not normalised yet.</summary>
    public bool IsInteger { get; }
}

namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>
/// Pure C# decoder for <c>KHR_draco_mesh_compression</c>: Draco triangular meshes of bitstream version 2.2 with
/// sequential or edgebreaker (standard and valence) connectivity. Point clouds and older bitstreams are rejected.
/// </summary>
public sealed class DracoDecoder : IDracoMeshDecoder
{
    /// <summary>Shared stateless instance.</summary>
    public static DracoDecoder Instance { get; } = new();

    /// <inheritdoc />
    public DracoDecodedMesh Decode(ReadOnlySpan<byte> data) => DecodeMesh(data);

    /// <summary>Decodes a Draco mesh into triangle indices and per-vertex attributes keyed by unique id.</summary>
    /// <exception cref="DracoException">The data is malformed or uses an unsupported feature.</exception>
    public static DracoDecodedMesh DecodeMesh(ReadOnlySpan<byte> data)
    {
        DracoMesh mesh;
        try
        {
            mesh = MeshDecoder.Decode(data.ToArray(), 0, data.Length);
        }
        catch (Exception e) when (e is IndexOutOfRangeException or ArgumentOutOfRangeException or OverflowException)
        {
            throw new DracoException($"Corrupted Draco data ({e.GetType().Name}).");
        }

        var indices = new uint[mesh.Faces.Length];
        for (var i = 0; i < indices.Length; i++) indices[i] = (uint)mesh.Faces[i];
        var attributes = new Dictionary<int, DracoDecodedAttribute>();
        foreach (var attribute in mesh.Attributes)
        {
            var components = attribute.Components;
            var values = new float[mesh.PointCount * components];
            for (var point = 0; point < mesh.PointCount; point++)
            {
                var source = attribute.ValueIndex(point) * components;
                if (source < 0 || source + components > attribute.Values.Length) throw new DracoException("Attribute value index out of range.");
                Array.Copy(attribute.Values, source, values, point * components, components);
            }
            var isInteger = attribute.DataType is not (DracoDataType.Float32 or DracoDataType.Float64);
            attributes[attribute.UniqueId] = new DracoDecodedAttribute(values, components, isInteger);
        }
        return new DracoDecodedMesh(indices, mesh.PointCount, attributes);
    }
}

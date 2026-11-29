namespace Sufficit.Graphics.Formats.Gltf;

/// <summary>Geometry decoded from a Draco payload, flattened per vertex as glTF accessors expect.</summary>
public sealed class DracoDecodedMesh
{
    /// <summary>Creates a decoded mesh.</summary>
    public DracoDecodedMesh(uint[] indices, int vertexCount, IReadOnlyDictionary<int, DracoDecodedAttribute> attributes)
    {
        Indices = indices;
        VertexCount = vertexCount;
        Attributes = attributes;
    }

    /// <summary>Triangle list indices.</summary>
    public uint[] Indices { get; }

    /// <summary>Number of vertices of every attribute.</summary>
    public int VertexCount { get; }

    /// <summary>Attributes by Draco unique id (the values of the extension's <c>attributes</c> object).</summary>
    public IReadOnlyDictionary<int, DracoDecodedAttribute> Attributes { get; }
}

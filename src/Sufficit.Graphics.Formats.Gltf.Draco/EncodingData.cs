// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Order in which a traversal met the vertices of an attribute (Draco <c>MeshAttributeIndicesEncodingData</c>).</summary>
internal sealed class EncodingData
{
    /// <summary>Corner through which each encoded value was reached.</summary>
    public List<int> DataToCorner { get; } = [];

    /// <summary>Encoded value index of each (attribute) vertex.</summary>
    public int[] VertexToData { get; private set; } = [];

    public int ValueCount { get; set; }

    public void Init(int vertices) => VertexToData = new int[vertices];
}

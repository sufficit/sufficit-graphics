// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>
/// Base of the mesh traversals (Draco <c>TraverserBase</c>) with the observer that records the encoding order
/// (Draco <c>MeshAttributeIndicesEncodingObserver</c>).
/// </summary>
internal abstract class Traverser(ICornerTable table, DracoMesh mesh, EncodingData encoding)
{
    private bool[] _visitedFaces = [];
    private bool[] _visitedVertices = [];

    public ICornerTable Table => table;
    public List<int> PointIds { get; } = [];

    public virtual void Start()
    {
        _visitedFaces = new bool[table.FaceCount];
        _visitedVertices = new bool[table.VertexCount];
    }

    public abstract void TraverseFromCorner(int corner);

    protected bool IsFaceVisited(int face) => face < 0 || _visitedFaces[face];

    protected bool IsCornerFaceVisited(int corner) => corner < 0 || _visitedFaces[corner / 3];

    protected void MarkFaceVisited(int face) => _visitedFaces[face] = true;

    protected bool IsVertexVisited(int vertex) => _visitedVertices[vertex];

    /// <summary>Marks a vertex and records its point as the next encoded value.</summary>
    protected void Visit(int vertex, int corner)
    {
        _visitedVertices[vertex] = true;
        PointIds.Add(mesh.Faces[corner]);
        encoding.DataToCorner.Add(corner);
        encoding.VertexToData[vertex] = encoding.ValueCount++;
    }

    protected static int FaceOf(int corner) => corner < 0 ? -1 : corner / 3;
}

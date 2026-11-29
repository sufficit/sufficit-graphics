// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Mesh connectivity built by the edgebreaker decoder (Draco <c>CornerTable</c>, decoding subset).</summary>
internal sealed class CornerTable : ICornerTable
{
    private readonly int[] _cornerToVertex;
    private readonly int[] _opposite;
    private readonly List<int> _vertexCorners;

    public CornerTable(int faces, int vertexCapacity)
    {
        _cornerToVertex = new int[faces * 3];
        _opposite = new int[faces * 3];
        Array.Fill(_cornerToVertex, -1);
        Array.Fill(_opposite, -1);
        _vertexCorners = new List<int>(vertexCapacity);
    }

    public int VertexCount => _vertexCorners.Count;
    public int FaceCount => _cornerToVertex.Length / 3;
    public int CornerCount => _cornerToVertex.Length;

    public int Opposite(int corner) => corner < 0 ? corner : _opposite[corner];
    public int Vertex(int corner) => corner < 0 ? -1 : _cornerToVertex[corner];
    public int LeftMostCorner(int vertex) => _vertexCorners[vertex];

    public int Next(int corner) => corner < 0 ? corner : (corner + 1) % 3 != 0 ? corner + 1 : corner - 2;
    public int Previous(int corner) => corner < 0 ? corner : corner % 3 != 0 ? corner - 1 : corner + 2;
    public int SwingRight(int corner) => Previous(Opposite(Previous(corner)));
    public int SwingLeft(int corner) => Next(Opposite(Next(corner)));

    public void SetOppositeCorners(int a, int b)
    {
        _opposite[a] = b;
        _opposite[b] = a;
    }

    public void MapCornerToVertex(int corner, int vertex) => _cornerToVertex[corner] = vertex;

    public int AddNewVertex()
    {
        _vertexCorners.Add(-1);
        return _vertexCorners.Count - 1;
    }

    public void SetLeftMostCorner(int vertex, int corner)
    {
        if (vertex >= 0) _vertexCorners[vertex] = corner;
    }

    public void MakeVertexIsolated(int vertex) => _vertexCorners[vertex] = -1;
}

// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Connectivity of one attribute: the mesh table cut along attribute seams (Draco <c>MeshAttributeCornerTable</c>).</summary>
internal sealed class AttributeCornerTable : ICornerTable
{
    private readonly CornerTable _table;
    private readonly bool[] _edgeOnSeam;
    private readonly bool[] _vertexOnSeam;
    private readonly int[] _cornerToVertex;
    private readonly List<int> _vertexToLeftMostCorner = [];

    public AttributeCornerTable(CornerTable table)
    {
        _table = table;
        _edgeOnSeam = new bool[table.CornerCount];
        _vertexOnSeam = new bool[table.VertexCount];
        _cornerToVertex = new int[table.CornerCount];
        Array.Fill(_cornerToVertex, -1);
    }

    public int VertexCount => _vertexToLeftMostCorner.Count;
    public int FaceCount => _table.FaceCount;
    public int CornerCount => _table.CornerCount;

    public int Opposite(int corner) => corner < 0 || _edgeOnSeam[corner] ? -1 : _table.Opposite(corner);
    public int Vertex(int corner) => corner < 0 ? -1 : _cornerToVertex[corner];
    public int LeftMostCorner(int vertex) => _vertexToLeftMostCorner[vertex];
    public bool IsCornerOnSeam(int corner) => _vertexOnSeam[_table.Vertex(corner)];

    private int SwingLeft(int corner) => _table.Next(Opposite(_table.Next(corner)));

    public void AddSeamEdge(int corner)
    {
        _edgeOnSeam[corner] = true;
        _vertexOnSeam[_table.Vertex(_table.Next(corner))] = true;
        _vertexOnSeam[_table.Vertex(_table.Previous(corner))] = true;
        var opposite = _table.Opposite(corner);
        if (opposite < 0) return;
        _edgeOnSeam[opposite] = true;
        _vertexOnSeam[_table.Vertex(_table.Next(opposite))] = true;
        _vertexOnSeam[_table.Vertex(_table.Previous(opposite))] = true;
    }

    /// <summary>Splits mesh vertices into attribute vertices wherever a seam edge separates their corners.</summary>
    public void RecomputeVertices()
    {
        _vertexToLeftMostCorner.Clear();
        var newVertices = 0;
        for (var v = 0; v < _table.VertexCount; v++)
        {
            var c = _table.LeftMostCorner(v);
            if (c < 0) continue;
            var firstVertex = newVertices++;
            var first = c;
            if (_vertexOnSeam[v])
            {
                for (var act = SwingLeft(first); act >= 0;)
                {
                    first = act;
                    act = SwingLeft(act);
                    if (act == c) throw new DracoException("Attribute seam loop around a vertex.");
                }
            }
            _cornerToVertex[first] = firstVertex;
            _vertexToLeftMostCorner.Add(first);
            for (var act = _table.SwingRight(first); act >= 0 && act != first; act = _table.SwingRight(act))
            {
                if (_edgeOnSeam[_table.Next(act)])
                {
                    firstVertex = newVertices++;
                    _vertexToLeftMostCorner.Add(act);
                }
                _cornerToVertex[act] = firstVertex;
            }
        }
    }
}

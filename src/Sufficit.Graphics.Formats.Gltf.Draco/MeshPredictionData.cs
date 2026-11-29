// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Connectivity and decoding order seen by a mesh prediction (Draco <c>MeshPredictionSchemeData</c>).</summary>
internal sealed class MeshPredictionData(ICornerTable table, List<int> dataToCorner, int[] vertexToData)
{
    public ICornerTable Table => table;
    public List<int> DataToCorner => dataToCorner;
    public int[] VertexToData => vertexToData;

    /// <summary>
    /// Parallelogram prediction across the edge opposite to <paramref name="corner"/>
    /// (Draco <c>ComputeParallelogramPrediction</c>); false when a vertex is not decoded yet.
    /// </summary>
    public bool Parallelogram(int entry, int corner, int[] data, int components, Span<int> prediction)
    {
        var opposite = table.Opposite(corner);
        if (opposite < 0) return false;
        var vertexOpposite = vertexToData[table.Vertex(opposite)];
        var vertexNext = vertexToData[table.Vertex(table.Next(opposite))];
        var vertexPrevious = vertexToData[table.Vertex(table.Previous(opposite))];
        if (vertexOpposite >= entry || vertexNext >= entry || vertexPrevious >= entry) return false;
        for (var c = 0; c < components; c++)
            prediction[c] = (int)((long)data[vertexNext * components + c] + data[vertexPrevious * components + c] - data[vertexOpposite * components + c]);
        return true;
    }
}

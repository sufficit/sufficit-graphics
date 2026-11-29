// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

internal sealed partial class EdgebreakerDecoder
{
    private static DracoException Corrupt() => new("Corrupted edgebreaker connectivity.");

    /// <summary>Rebuilds the corner table from the symbols; returns the number of connectivity vertices.</summary>
    private int DecodeConnectivity(int symbolCount)
    {
        var activeCorners = new List<int>();
        var splitActiveCorners = new Dictionary<int, int>();
        var invalidVertices = new List<int>();
        var removeInvalidVertices = _attributeData.Count == 0;
        var maxVertices = _isVertexHole.Length;
        var faces = 0;
        var t = Table;
        for (var symbolId = 0; symbolId < symbolCount; symbolId++)
        {
            var face = faces++;
            var checkSplit = false;
            var symbol = _traversal.DecodeSymbol();
            if (symbol == EdgebreakerTraversal.TopologyC)
            {
                if (activeCorners.Count == 0) throw Corrupt();
                var cornerA = activeCorners[^1];
                var vertexX = t.Vertex(t.Next(cornerA));
                var cornerB = t.Next(t.LeftMostCorner(vertexX));
                if (cornerA == cornerB || t.Opposite(cornerA) >= 0 || t.Opposite(cornerB) >= 0) throw Corrupt();
                var corner = 3 * face;
                t.SetOppositeCorners(cornerA, corner + 1);
                t.SetOppositeCorners(cornerB, corner + 2);
                var vertexAPrevious = t.Vertex(t.Previous(cornerA));
                var vertexBNext = t.Vertex(t.Next(cornerB));
                if (vertexX == vertexAPrevious || vertexX == vertexBNext) throw Corrupt();
                t.MapCornerToVertex(corner, vertexX);
                t.MapCornerToVertex(corner + 1, vertexBNext);
                t.MapCornerToVertex(corner + 2, vertexAPrevious);
                t.SetLeftMostCorner(vertexAPrevious, corner + 2);
                _isVertexHole[vertexX] = false;
                activeCorners[^1] = corner;
            }
            else if (symbol is EdgebreakerTraversal.TopologyR or EdgebreakerTraversal.TopologyL)
            {
                if (activeCorners.Count == 0) throw Corrupt();
                var cornerA = activeCorners[^1];
                if (t.Opposite(cornerA) >= 0) throw Corrupt();
                var corner = 3 * face;
                int opposite, cornerL, cornerR;
                if (symbol == EdgebreakerTraversal.TopologyR) (opposite, cornerL, cornerR) = (corner + 2, corner + 1, corner);
                else (opposite, cornerL, cornerR) = (corner + 1, corner, corner + 2);
                t.SetOppositeCorners(opposite, cornerA);
                var newVertex = t.AddNewVertex();
                if (t.VertexCount > maxVertices) throw Corrupt();
                t.MapCornerToVertex(opposite, newVertex);
                t.SetLeftMostCorner(newVertex, opposite);
                var vertexR = t.Vertex(t.Previous(cornerA));
                t.MapCornerToVertex(cornerR, vertexR);
                t.SetLeftMostCorner(vertexR, cornerR);
                t.MapCornerToVertex(cornerL, t.Vertex(t.Next(cornerA)));
                activeCorners[^1] = corner;
                checkSplit = true;
            }
            else if (symbol == EdgebreakerTraversal.TopologyS)
            {
                if (activeCorners.Count == 0) throw Corrupt();
                var cornerB = activeCorners[^1];
                activeCorners.RemoveAt(activeCorners.Count - 1);
                if (splitActiveCorners.TryGetValue(symbolId, out var split)) activeCorners.Add(split);
                if (activeCorners.Count == 0) throw Corrupt();
                var cornerA = activeCorners[^1];
                if (cornerA == cornerB || t.Opposite(cornerA) >= 0 || t.Opposite(cornerB) >= 0) throw Corrupt();
                var corner = 3 * face;
                t.SetOppositeCorners(cornerA, corner + 2);
                t.SetOppositeCorners(cornerB, corner + 1);
                var vertexP = t.Vertex(t.Previous(cornerA));
                t.MapCornerToVertex(corner, vertexP);
                t.MapCornerToVertex(corner + 1, t.Vertex(t.Next(cornerA)));
                var vertexBPrevious = t.Vertex(t.Previous(cornerB));
                t.MapCornerToVertex(corner + 2, vertexBPrevious);
                t.SetLeftMostCorner(vertexBPrevious, corner + 2);
                var cornerN = t.Next(cornerB);
                var vertexN = t.Vertex(cornerN);
                _traversal.MergeVertices(vertexP, vertexN);
                t.SetLeftMostCorner(vertexP, t.LeftMostCorner(vertexN));
                var firstCorner = cornerN;
                while (cornerN >= 0)
                {
                    t.MapCornerToVertex(cornerN, vertexP);
                    cornerN = t.SwingLeft(cornerN);
                    if (cornerN == firstCorner) throw Corrupt();
                }
                t.MakeVertexIsolated(vertexN);
                if (removeInvalidVertices) invalidVertices.Add(vertexN);
                activeCorners[^1] = corner;
            }
            else if (symbol == EdgebreakerTraversal.TopologyE)
            {
                var corner = 3 * face;
                var first = t.AddNewVertex();
                t.MapCornerToVertex(corner, first);
                t.MapCornerToVertex(corner + 1, t.AddNewVertex());
                t.MapCornerToVertex(corner + 2, t.AddNewVertex());
                if (t.VertexCount > maxVertices) throw Corrupt();
                t.SetLeftMostCorner(first, corner);
                t.SetLeftMostCorner(first + 1, corner + 1);
                t.SetLeftMostCorner(first + 2, corner + 2);
                activeCorners.Add(corner);
                checkSplit = true;
            }
            else throw Corrupt();

            _traversal.NewActiveCornerReached(activeCorners[^1]);
            if (!checkSplit) continue;
            var encoderSymbol = symbolCount - symbolId - 1;
            while (IsTopologySplit(encoderSymbol, out var edge, out var encoderSplitSymbol))
            {
                if (encoderSplitSymbol < 0) throw Corrupt();
                var top = activeCorners[^1];
                var newActive = edge == 1 ? t.Next(top) : t.Previous(top);
                splitActiveCorners[symbolCount - encoderSplitSymbol - 1] = newActive;
            }
        }
        if (t.VertexCount > maxVertices) throw Corrupt();

        while (activeCorners.Count > 0)
        {
            var corner = activeCorners[^1];
            activeCorners.RemoveAt(activeCorners.Count - 1);
            if (!_traversal.DecodeStartFaceConfiguration()) continue;
            // Interior configuration: close the hole with one more face.
            if (faces >= t.FaceCount) throw Corrupt();
            var vertexN = t.Vertex(t.Next(corner));
            var cornerB = t.Next(t.LeftMostCorner(vertexN));
            var vertexX = t.Vertex(t.Next(cornerB));
            var cornerC = t.Next(t.LeftMostCorner(vertexX));
            if (corner == cornerB || corner == cornerC || cornerB == cornerC) throw Corrupt();
            if (t.Opposite(corner) >= 0 || t.Opposite(cornerB) >= 0 || t.Opposite(cornerC) >= 0) throw Corrupt();
            var vertexP = t.Vertex(t.Next(cornerC));
            var newCorner = 3 * faces++;
            t.SetOppositeCorners(newCorner, corner);
            t.SetOppositeCorners(newCorner + 1, cornerB);
            t.SetOppositeCorners(newCorner + 2, cornerC);
            t.MapCornerToVertex(newCorner, vertexX);
            t.MapCornerToVertex(newCorner + 1, vertexP);
            t.MapCornerToVertex(newCorner + 2, vertexN);
            for (var c = 0; c < 3; c++) _isVertexHole[t.Vertex(newCorner + c)] = false;
        }
        if (faces != t.FaceCount) throw Corrupt();

        // Move the last valid vertices into the slots left by vertices merged on split symbols.
        var vertices = t.VertexCount;
        foreach (var invalid in invalidVertices)
        {
            var source = vertices - 1;
            while (t.LeftMostCorner(source) < 0) source = --vertices - 1;
            if (source < invalid) continue;
            foreach (var c in VertexCorners(t, source))
            {
                if (t.Vertex(c) != source) throw Corrupt();
                t.MapCornerToVertex(c, invalid);
            }
            t.SetLeftMostCorner(invalid, t.LeftMostCorner(source));
            t.MakeVertexIsolated(source);
            _isVertexHole[invalid] = _isVertexHole[source];
            _isVertexHole[source] = false;
            vertices--;
        }
        return vertices;
    }

    /// <summary>Corners around a vertex: swing left from the left-most corner, then right (Draco <c>VertexCornersIterator</c>).</summary>
    private static List<int> VertexCorners(ICornerTable table, int vertex)
    {
        var result = new List<int>();
        var start = table.LeftMostCorner(vertex);
        if (start < 0) return result;
        result.Add(start);
        for (var c = table.SwingLeft(start); c >= 0; c = table.SwingLeft(c))
        {
            if (c == start) return result;
            result.Add(c);
        }
        for (var c = table.SwingRight(start); c >= 0; c = table.SwingRight(c)) result.Add(c);
        return result;
    }
}

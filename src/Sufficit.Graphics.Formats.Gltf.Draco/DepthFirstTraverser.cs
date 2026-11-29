// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Depth-first face traversal that mirrors the edgebreaker encoder (Draco <c>DepthFirstTraverser</c>).</summary>
internal sealed class DepthFirstTraverser(ICornerTable table, DracoMesh mesh, EncodingData encoding) : Traverser(table, mesh, encoding)
{
    private readonly List<int> _stack = [];

    public override void TraverseFromCorner(int corner)
    {
        if (IsCornerFaceVisited(corner)) return;
        _stack.Clear();
        _stack.Add(corner);
        var nextVertex = Table.Vertex(Table.Next(corner));
        var previousVertex = Table.Vertex(Table.Previous(corner));
        if (nextVertex < 0 || previousVertex < 0) throw new DracoException("Traversal reached a corner without a vertex.");
        if (!IsVertexVisited(nextVertex)) Visit(nextVertex, Table.Next(corner));
        if (!IsVertexVisited(previousVertex)) Visit(previousVertex, Table.Previous(corner));

        while (_stack.Count > 0)
        {
            corner = _stack[^1];
            var face = FaceOf(corner);
            if (corner < 0 || IsFaceVisited(face))
            {
                _stack.RemoveAt(_stack.Count - 1);
                continue;
            }
            while (true)
            {
                MarkFaceVisited(face);
                var vertex = Table.Vertex(corner);
                if (vertex < 0) throw new DracoException("Traversal reached a corner without a vertex.");
                if (!IsVertexVisited(vertex))
                {
                    var onBoundary = Table.IsOnBoundary(vertex);
                    Visit(vertex, corner);
                    if (!onBoundary)
                    {
                        corner = Table.RightCorner(corner);
                        face = FaceOf(corner);
                        if (face < 0) throw new DracoException("Interior vertex without a right face.");
                        continue;
                    }
                }
                var right = Table.RightCorner(corner);
                var left = Table.LeftCorner(corner);
                var rightFace = FaceOf(right);
                var leftFace = FaceOf(left);
                if (IsFaceVisited(rightFace))
                {
                    if (IsFaceVisited(leftFace))
                    {
                        _stack.RemoveAt(_stack.Count - 1);
                        break;
                    }
                    corner = left;
                    face = leftFace;
                }
                else if (IsFaceVisited(leftFace))
                {
                    corner = right;
                    face = rightFace;
                }
                else
                {
                    _stack[^1] = left;
                    _stack.Add(right);
                    break;
                }
            }
        }
    }
}

// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Traversal that prefers vertices with more already-decoded neighbours (Draco <c>MaxPredictionDegreeTraverser</c>).</summary>
internal sealed class MaxDegreeTraverser(ICornerTable table, DracoMesh mesh, EncodingData encoding) : Traverser(table, mesh, encoding)
{
    private const int MaxPriority = 3;
    private readonly List<int>[] _stacks = [[], [], []];
    private int[] _degree = [];
    private int _bestPriority;

    public override void Start()
    {
        base.Start();
        _degree = new int[Table.VertexCount];
    }

    public override void TraverseFromCorner(int corner)
    {
        if (_degree.Length == 0) return;
        _stacks[0].Add(corner);
        _bestPriority = 0;
        var nextVertex = Table.Vertex(Table.Next(corner));
        var previousVertex = Table.Vertex(Table.Previous(corner));
        var tipVertex = Table.Vertex(corner);
        if (nextVertex < 0 || previousVertex < 0 || tipVertex < 0) throw new DracoException("Traversal reached a corner without a vertex.");
        if (!IsVertexVisited(nextVertex)) Visit(nextVertex, Table.Next(corner));
        if (!IsVertexVisited(previousVertex)) Visit(previousVertex, Table.Previous(corner));
        if (!IsVertexVisited(tipVertex)) Visit(tipVertex, corner);

        while ((corner = PopNext()) >= 0)
        {
            if (IsCornerFaceVisited(corner)) continue;
            while (true)
            {
                MarkFaceVisited(corner / 3);
                var vertex = Table.Vertex(corner);
                if (!IsVertexVisited(vertex)) Visit(vertex, corner);
                var right = Table.RightCorner(corner);
                var left = Table.LeftCorner(corner);
                var rightVisited = IsFaceVisited(FaceOf(right));
                var leftVisited = IsFaceVisited(FaceOf(left));
                if (!leftVisited)
                {
                    var priority = Priority(left);
                    if (rightVisited && priority <= _bestPriority)
                    {
                        corner = left;
                        continue;
                    }
                    Push(left, priority);
                }
                if (!rightVisited)
                {
                    var priority = Priority(right);
                    if (priority <= _bestPriority)
                    {
                        corner = right;
                        continue;
                    }
                    Push(right, priority);
                }
                break;
            }
        }
    }

    private int PopNext()
    {
        for (var i = _bestPriority; i < MaxPriority; i++)
        {
            var stack = _stacks[i];
            if (stack.Count == 0) continue;
            var corner = stack[^1];
            stack.RemoveAt(stack.Count - 1);
            _bestPriority = i;
            return corner;
        }
        return -1;
    }

    private void Push(int corner, int priority)
    {
        _stacks[priority].Add(corner);
        if (priority < _bestPriority) _bestPriority = priority;
    }

    private int Priority(int corner)
    {
        var tip = Table.Vertex(corner);
        var priority = 0;
        if (!IsVertexVisited(tip)) priority = ++_degree[tip] > 1 ? 1 : 2;
        return Math.Min(priority, MaxPriority - 1);
    }
}

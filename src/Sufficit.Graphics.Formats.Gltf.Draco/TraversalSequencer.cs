// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Points in the order a mesh traversal first reaches their vertices (Draco <c>MeshTraversalSequencer</c>).</summary>
internal sealed class TraversalSequencer(DracoMesh mesh, EncodingData encoding, Traverser traverser) : PointSequencer
{
    public override List<int> GenerateSequence()
    {
        traverser.Start();
        for (var face = 0; face < traverser.Table.FaceCount; face++) traverser.TraverseFromCorner(3 * face);
        return traverser.PointIds;
    }

    public override void UpdatePointToValueMapping(PointAttribute attribute)
    {
        var map = new int[mesh.PointCount];
        for (var corner = 0; corner < mesh.Faces.Length; corner++)
        {
            var point = mesh.Faces[corner];
            var vertex = traverser.Table.Vertex(corner);
            if (vertex < 0) throw new DracoException("Corner without a vertex.");
            var entry = encoding.VertexToData[vertex];
            if (point >= map.Length || entry >= map.Length) throw new DracoException("Attribute value index out of range.");
            map[point] = entry;
        }
        attribute.PointToValue = map;
    }
}

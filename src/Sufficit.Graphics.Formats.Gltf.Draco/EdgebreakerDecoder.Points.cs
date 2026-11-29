// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

internal sealed partial class EdgebreakerDecoder
{
    /// <summary>Creates one point per vertex and attribute-seam wedge, and writes the faces as point indices.</summary>
    private void AssignPointsToCorners(int connectivityVertices)
    {
        var t = Table;
        var mesh = Owner.Mesh;
        var faces = new int[t.CornerCount];
        if (_attributeData.Count == 0)
        {
            for (var c = 0; c < faces.Length; c++) faces[c] = t.Vertex(c);
            mesh.Faces = faces;
            mesh.PointCount = connectivityVertices;
            return;
        }

        var points = 0;
        for (var v = 0; v < t.VertexCount; v++)
        {
            var c = t.LeftMostCorner(v);
            if (c < 0) continue; // Isolated vertex.
            var first = c;
            if (!_isVertexHole[v])
            {
                // Interior vertex: start at a seam so that the wedge before it is not split in two.
                foreach (var data in _attributeData)
                {
                    var connectivity = data.Connectivity!;
                    if (!connectivity.IsCornerOnSeam(c)) continue;
                    var vertex = connectivity.Vertex(c);
                    var seamFound = false;
                    for (var act = t.SwingRight(c); act != c; act = t.SwingRight(act))
                    {
                        if (act < 0) throw Corrupt();
                        if (connectivity.Vertex(act) != vertex)
                        {
                            first = act;
                            seamFound = true;
                            break;
                        }
                    }
                    if (seamFound) break;
                }
            }

            c = first;
            faces[c] = points++;
            var previous = c;
            for (c = t.SwingRight(c); c >= 0 && c != first; c = t.SwingRight(c))
            {
                var seam = false;
                foreach (var data in _attributeData)
                    if (data.Connectivity!.Vertex(c) != data.Connectivity.Vertex(previous))
                    {
                        seam = true;
                        break;
                    }
                faces[c] = seam ? points++ : faces[previous];
                previous = c;
            }
        }
        mesh.Faces = faces;
        mesh.PointCount = points;
    }
}

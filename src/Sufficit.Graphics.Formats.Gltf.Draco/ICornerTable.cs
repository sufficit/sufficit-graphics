// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Corner-table connectivity shared by the mesh and the per-attribute tables; -1 is an invalid index.</summary>
internal interface ICornerTable
{
    int VertexCount { get; }
    int FaceCount { get; }
    int CornerCount { get; }
    int Opposite(int corner);
    int Vertex(int corner);
    int LeftMostCorner(int vertex);

    int Next(int corner) => corner < 0 ? corner : (corner + 1) % 3 != 0 ? corner + 1 : corner - 2;
    int Previous(int corner) => corner < 0 ? corner : corner % 3 != 0 ? corner - 1 : corner + 2;
    int SwingRight(int corner) => Previous(Opposite(Previous(corner)));
    int SwingLeft(int corner) => Next(Opposite(Next(corner)));
    int LeftCorner(int corner) => corner < 0 ? -1 : Opposite(Previous(corner));
    int RightCorner(int corner) => corner < 0 ? -1 : Opposite(Next(corner));

    bool IsOnBoundary(int vertex)
    {
        var corner = LeftMostCorner(vertex);
        return corner < 0 || SwingLeft(corner) < 0;
    }
}

using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics;

/// <summary>Primitive topology, numbered like WebGL/glTF.</summary>
public enum PrimitiveTopology
{
    /// <summary>Points.</summary>
    Points = 0,
    /// <summary>Line list.</summary>
    Lines = 1,
    /// <summary>Closed line loop.</summary>
    LineLoop = 2,
    /// <summary>Line strip.</summary>
    LineStrip = 3,
    /// <summary>Triangle list.</summary>
    Triangles = 4,
    /// <summary>Triangle strip.</summary>
    TriangleStrip = 5,
    /// <summary>Triangle fan.</summary>
    TriangleFan = 6
}

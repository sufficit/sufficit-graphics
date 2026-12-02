namespace Sufficit.Graphics.Geometry;

/// <summary>Where a primitive along +Y has its origin.</summary>
public enum MeshPivot
{
    /// <summary>The origin is at the middle of the height (Babylon.js and three.js cylinders).</summary>
    Center = 0,
    /// <summary>The origin is at the bottom: the shape stands on y = 0.</summary>
    Base = 1,
}

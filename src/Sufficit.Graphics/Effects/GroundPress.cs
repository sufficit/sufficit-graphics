using System.Numerics;

namespace Sufficit.Graphics.Effects;

/// <summary>A load on the ground, such as a shoe, that flattens nearby materials with a <see cref="Assets.Material.PressResponse"/>.</summary>
/// <param name="Position">World position of the contact, at ground height.</param>
/// <param name="Heading">Rotation around +Y in radians; 0 points the long axis along +Z, and a quarter turn along +X.</param>
/// <param name="Load">Pressure, from 0 (none) to 1 (full).</param>
public readonly record struct GroundPress(Vector3 Position, float Heading, float Load)
{
    /// <summary>Presses a renderer reads from <see cref="Scene.Presses"/>; later entries are ignored.</summary>
    public const int Max = 24;
    /// <summary>Half length of the flattened ellipse along the heading, in metres.</summary>
    public const float HalfLength = .31f;
    /// <summary>Half width of the flattened ellipse, in metres.</summary>
    public const float HalfWidth = .23f;
}

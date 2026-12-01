using System.Numerics;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// What the per-pixel light limit needs to rank a point or spot light in a cluster (C25): world position and direction, the
/// peak intensity (largest colour channel times intensity), the glTF range (0: none) and the spot cone cosines (a point
/// light has an outer cosine of -1).
/// </summary>
internal readonly record struct ClusterLight(Vector3 Position, Vector3 Direction, float Peak, float Range, float CosInner, float CosOuter);

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// What rebuilding the draw lists took: total milliseconds per stage since the renderer was created. The stages add up to
/// <see cref="WebGpuStats.RebuildMs"/>.
/// </summary>
/// <param name="Resources">Registering the meshes, materials and pipelines of every node.</param>
/// <param name="Release">Finding and releasing what nothing references any more.</param>
/// <param name="Sets">The instance sets culled on the GPU.</param>
/// <param name="Parts">The part table and its sorted draw orders.</param>
public readonly record struct FrameRebuildTimings(double Resources, double Release, double Sets, double Parts);

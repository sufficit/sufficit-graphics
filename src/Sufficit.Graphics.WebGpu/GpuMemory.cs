namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Estimated GPU memory in bytes per category, computed in C# from what the renderer uploaded and allocated (the
/// executors report nothing). Drivers pad and align, so treat it as a lower bound and compare runs, as with any engine's
/// estimate.
/// </summary>
/// <param name="Textures">Material textures: RGBA8 with full mip chains, KTX2 as 16-byte 4x4 blocks.</param>
/// <param name="Meshes">Vertex streams (104 bytes per vertex) and 32-bit indices.</param>
/// <param name="Buffers">Material uniforms, morph deltas, object slots and the globals.</param>
/// <param name="RenderTargets">Depth, HDR and MSAA targets, the opaque copy with its mips, the reflection and bloom targets, at the last frame size.</param>
/// <param name="ShadowMaps">Cascade, spot and point shadow arrays and transmissive tint layers, counted only while allocated (on first use, released when shadows are off or unused for a while).</param>
/// <param name="Environment">Prefiltered specular cube and BRDF LUT.</param>
public sealed record GpuMemory(long Textures, long Meshes, long Buffers, long RenderTargets, long ShadowMaps, long Environment)
{
    /// <summary>Sum of every category.</summary>
    public long Total => Textures + Meshes + Buffers + RenderTargets + ShadowMaps + Environment;

    /// <inheritdoc />
    public override string ToString() => FormattableString.Invariant(
        $"{Mib(Total):0.0} MiB (textures {Mib(Textures):0.0}, meshes {Mib(Meshes):0.0}, buffers {Mib(Buffers):0.0}, targets {Mib(RenderTargets):0.0}, shadows {Mib(ShadowMaps):0.0}, environment {Mib(Environment):0.0})");

    private static double Mib(long bytes) => bytes / 1048576.0;
}

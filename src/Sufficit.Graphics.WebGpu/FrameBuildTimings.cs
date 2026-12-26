namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// C# time to build a frame packet, by stage, smoothed over about ten frames, in milliseconds. Part of
/// <see cref="WebGpuStats.CSharpMs"/>, which also holds the application's frame callback and the sky.
/// </summary>
/// <param name="Scene">Following scene changes and updating the world matrices.</param>
/// <param name="Collect">Posing the nodes into draw items (skinning included).</param>
/// <param name="Objects">Writing the object slots and preparing the sets culled on the GPU.</param>
/// <param name="Culling">Culling and batching the opaque and blended draws.</param>
/// <param name="Shadows">Fitting, caching and batching the shadow passes.</param>
/// <param name="Lights">Gathering and clustering the lights.</param>
/// <param name="Packet">Water, the reflection, the pass graph and writing the packet.</param>
public readonly record struct FrameBuildTimings(double Scene, double Collect, double Objects, double Culling, double Shadows, double Lights, double Packet)
{
    /// <summary>The whole packet build.</summary>
    public double Total => Scene + Collect + Objects + Culling + Shadows + Lights + Packet;
}

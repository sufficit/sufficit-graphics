using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

internal static partial class PacketScenarios
{
    /// <summary>A named sequence: the builder (created by the renderer's path), its camera and lighting, and the steps.</summary>
    internal sealed record Scenario(string Name, Func<(FrameBuilder Builder, OrbitCamera Camera, SceneLighting Lighting, Step[] Steps)> Create);
}

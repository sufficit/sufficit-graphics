using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// C22: ambient occlusion is a pass of its own whose resolution and samples C# decides (AmbientOcclusionQuality); the
/// output pass reads its target. Automatic halves the resolution on mobile GPUs only.
/// </summary>
public class OcclusionPassTests
{
    private static PacketReader Frame(SceneLighting lighting, bool mobile = false)
    {
        var scene = TestScenes.Box();
        var drawn = WebGpuRenderer.DrawnScene(scene, true, out _);
        var builder = new FrameBuilder(drawn, new GpuResources(drawn, scene.Water), scene) { Quality = mobile ? RenderQualityDecision.Decide(new WebGpuViewOptions(), "arm bifrost", null) : null };
        return new PacketReader(builder.Build(new OrbitCamera { Target = Vector3.Zero, Radius = 9, Beta = 1.05f, Far = 200 }, 1.5f, lighting));
    }

    // The occlusion entry of the pass graph (argument: resolution divisor) and globals ao.z and ao.w.
    private static (uint? Scale, float Divisor, float Samples) Occlusion(PacketReader p)
    {
        var entry = p.Passes.SingleOrDefault(e => e[0] == PassGraph.Occlusion);
        var ao = p.Header(0) + GlobalsLayout.Ao;
        return (entry?[17], p.Words[ao + 2], p.Words[ao + 3]);
    }

    [Theory]
    [InlineData(AmbientOcclusionQuality.High, false, 1u, 12f)]
    [InlineData(AmbientOcclusionQuality.Medium, false, 2u, 12f)]
    [InlineData(AmbientOcclusionQuality.Low, false, 2u, 6f)]
    [InlineData(AmbientOcclusionQuality.Automatic, false, 1u, 12f)]
    [InlineData(AmbientOcclusionQuality.Automatic, true, 2u, 12f)]
    [InlineData(AmbientOcclusionQuality.High, true, 1u, 12f)]
    public void TheQualityDecidesTheDivisorAndTheSamples(AmbientOcclusionQuality quality, bool mobile, uint scale, float samples)
    {
        var p = Frame(new SceneLighting { Environment = null, AmbientOcclusionQuality = quality }, mobile);
        Assert.Equal((scale, (float)scale, samples), Occlusion(p));
        var kinds = p.Passes.Select(e => (RenderPassKind)e[1]).ToArray();
        Assert.Equal([RenderPassKind.AmbientOcclusion, RenderPassKind.Output], kinds[^2..]);
    }

    [Fact]
    public void NoStrengthOrARawDebugViewSkipsThePass()
    {
        Assert.Equal((null, 0f, 0f), Occlusion(Frame(new SceneLighting { Environment = null, AmbientOcclusion = 0 })));
        Assert.Equal((null, 0f, 0f), Occlusion(Frame(new SceneLighting { Environment = null, DebugView = DebugView.BaseColor })));
        Assert.Equal((null, 0f, 0f), Occlusion(Frame(new SceneLighting { Environment = null, DebugView = DebugView.Overdraw })));
        // Views that keep the shading keep the occlusion.
        Assert.Equal((1u, 1f, 12f), Occlusion(Frame(new SceneLighting { Environment = null, DebugView = DebugView.DirectOnly })));
        var fidelity = new SceneLighting();
        fidelity.UseFidelityPreset();
        Assert.Equal((null, 0f, 0f), Occlusion(Frame(fidelity)));
    }

    [Theory]
    [InlineData("arm bifrost Mali-G72", true)]
    [InlineData("arm valhall", true)]
    [InlineData("qualcomm adreno-7xx", true)]
    [InlineData("img-tec powervr", true)]
    [InlineData("ARM | Mali-G610 | Vulkan", true)]
    [InlineData("amd rdna-2", false)]
    [InlineData("nvidia ampere", false)]
    [InlineData("google swiftshader", false)]
    [InlineData("apple metal-3", false)]
    [InlineData("intel xe-lpg", false)]
    [InlineData("Mesa | llvmpipe (LLVM 19.1.1, 256 bits) | Vulkan", false)]
    [InlineData("webgpu", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void MobileAdaptersAreRecognisedByVendorOrArchitecture(string? adapter, bool mobile) =>
        Assert.Equal(mobile, OcclusionSettings.IsMobileAdapter(adapter));

    [Fact]
    public void TheMemoryEstimateCountsTheTargetAtItsDivisor()
    {
        Assert.Equal(GpuMemoryEstimator.RenderTargets(101, 51, 1) + 51 * 26 * 4, GpuMemoryEstimator.RenderTargets(101, 51, 1, 2));
        Assert.Equal(GpuMemoryEstimator.RenderTargets(101, 51, 1) + 101 * 51 * 4, GpuMemoryEstimator.RenderTargets(101, 51, 1, 1));
    }
}

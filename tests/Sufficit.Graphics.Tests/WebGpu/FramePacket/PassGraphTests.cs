using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

/// <summary>M4: the packet describes the frame's passes in submission order; the executors only walk the list.</summary>
public class PassGraphTests
{
    private static PacketReader Frame(Scene scene, SceneLighting lighting)
    {
        var drawn = WebGpuRenderer.DrawnScene(scene, true, out _);
        var builder = new FrameBuilder(drawn, new GpuResources(drawn, scene.Water), scene);
        return new PacketReader(builder.Build(new OrbitCamera { Target = Vector3.Zero, Radius = 9, Beta = 1.05f, Far = 200 }, 1.5f, lighting));
    }

    [Fact]
    public void EveryPassOfAFullSceneIsDescribedInSubmissionOrder()
    {
        var p = Frame(TestScenes.Everything(), new SceneLighting { Environment = null, PointShadows = 1 });
        Assert.Equal(p.Words.Length, p.Length);
        Assert.Equal(PassGraph.EntryWords, p.Header(40));
        var passes = p.Passes;
        var kinds = passes.Select(e => (RenderPassKind)e[1]).ToArray();
        var shadows = p.ShadowPasses;
        // Cascades, spot, point faces; then the tint passes and their copy; the mirror; opaque; copy; transparent; bloom;
        // ambient occlusion; output.
        Assert.All(kinds[..p.Header(21)], k => Assert.Equal(RenderPassKind.CascadeShadow, k));
        Assert.Equal(RenderPassKind.SpotShadow, kinds[p.Header(21)]);
        Assert.All(kinds[(p.Header(21) + p.Header(27))..shadows], k => Assert.Equal(RenderPassKind.PointShadow, k));
        var tint = passes.Count(e => e[1] == (uint)RenderPassKind.TransmissiveShadow && e[0] == PassGraph.DrawPass);
        Assert.Equal(p.Header(33), tint);
        Assert.Equal([RenderPassKind.TransmissiveShadow, RenderPassKind.Reflection, RenderPassKind.Opaque, RenderPassKind.SceneCopy,
            RenderPassKind.Transparent, RenderPassKind.Bloom, RenderPassKind.AmbientOcclusion, RenderPassKind.Output], kinds[(shadows + tint)..]);
        Assert.Equal([PassGraph.CopyTint, PassGraph.DrawPass, PassGraph.DrawPass, PassGraph.CopyScene, PassGraph.DrawPass, PassGraph.Bloom, PassGraph.Occlusion,
            PassGraph.Output],
            passes[(shadows + tint)..].Select(e => e[0]).ToArray());

        // Draw slices cover each list exactly once, in order.
        uint SumOf(uint list) => (uint)passes.Where(e => e[0] == PassGraph.DrawPass && e[13] == list).Sum(e => e[15]);
        Assert.Equal((uint)p.Header(1), SumOf(PassGraph.MainDraws));
        Assert.Equal((uint)p.Header(5), SumOf(PassGraph.ShadowDraws));
        Assert.Equal((uint)p.Header(11), SumOf(PassGraph.MirrorDraws));
        Assert.Equal((uint)p.Header(35), SumOf(PassGraph.TintDraws));
        var opaque = passes.Single(e => e[1] == (uint)RenderPassKind.Opaque);
        var transparent = passes.Single(e => e[1] == (uint)RenderPassKind.Transparent);
        Assert.Equal((uint)p.Header(14), opaque[15]);
        Assert.Equal(opaque[15], transparent[14]);
        Assert.Equal(PassGraph.Water | PassGraph.Rain, transparent[16]);
        Assert.Equal(PassGraph.DepthReadOnly, transparent[7]);
        Assert.Equal(0u, opaque[4] & PassGraph.DiscardMultisampled); // the copy reads the resolved colour
    }

    [Theory]
    [InlineData(2, .05f, DebugView.None, true)]
    [InlineData(1, .05f, DebugView.None, false)]
    [InlineData(2, 0f, DebugView.None, false)]
    [InlineData(2, .05f, DebugView.BaseColor, false)]
    public void ReducedFogIsAPassJustBeforeTheOutput(int scale, float density, DebugView view, bool expected)
    {
        var scene = TestScenes.Box();
        scene.Weather.FogDensity = density;
        var drawn = WebGpuRenderer.DrawnScene(scene, true, out _);
        var quality = RenderQualityDecision.Decide(new WebGpuViewOptions { FogScale = scale }, "nvidia pascal", null);
        var builder = new FrameBuilder(drawn, new GpuResources(drawn, scene.Water), scene) { Quality = quality };
        var p = new PacketReader(builder.Build(new OrbitCamera { Target = Vector3.Zero, Radius = 9, Beta = 1.05f, Far = 200 }, 1.5f,
            new SceneLighting { Environment = null, DebugView = view }));
        Assert.Equal(PassGraph.Output, p.Passes[^1][0]);
        Assert.Equal(expected ? 1 : 0, p.Passes.Count(e => e[0] == PassGraph.Fog));
        if (!expected) return;
        Assert.Equal((PassGraph.Fog, (uint)RenderPassKind.Fog, (uint)scale), (p.Passes[^2][0], p.Passes[^2][1], p.Passes[^2][17]));
    }

    [Theory]
    [InlineData(1, 0f, PassGraph.SkipFog | PassGraph.SkipFogMarch | PassGraph.SkipSky)]
    [InlineData(1, .05f, PassGraph.SkipSky)]
    [InlineData(2, .05f, PassGraph.SkipFogMarch | PassGraph.SkipSky)]
    public void TheOutputPassNamesThePartsTheFrameDoesNotReach(int scale, float density, uint expected)
    {
        var scene = TestScenes.Box();
        scene.Weather.FogDensity = density;
        var drawn = WebGpuRenderer.DrawnScene(scene, true, out _);
        var quality = RenderQualityDecision.Decide(new WebGpuViewOptions { FogScale = scale }, "nvidia pascal", null);
        var builder = new FrameBuilder(drawn, new GpuResources(drawn, scene.Water), scene) { Quality = quality };
        var p = new PacketReader(builder.Build(new OrbitCamera { Target = Vector3.Zero, Radius = 9, Beta = 1.05f, Far = 200 }, 1.5f,
            new SceneLighting { Environment = null }));
        Assert.Equal((PassGraph.Output, expected), (p.Passes[^1][0], p.Passes[^1][17]));
    }

    [Theory]
    [InlineData(0f, false, 0f)]
    [InlineData(.5f, true, .5f)]
    [InlineData(3f, true, 1f)]
    public void SharpeningIsAPartOfTheOutputPassOnlyWhenAsked(float sharpness, bool added, float written)
    {
        var scene = TestScenes.Box();
        var drawn = WebGpuRenderer.DrawnScene(scene, true, out _);
        var builder = new FrameBuilder(drawn, new GpuResources(drawn, scene.Water), scene);
        var words = builder.Build(new OrbitCamera { Target = Vector3.Zero, Radius = 9, Beta = 1.05f, Far = 200 }, 1.5f,
            new SceneLighting { Environment = null, Sharpness = sharpness });
        var p = new PacketReader(words);
        Assert.Equal(added, (p.Passes[^1][17] & PassGraph.AddSharpen) != 0);
        Assert.Equal(written, p.Words[p.Header(0) + GlobalsLayout.Debug + 2]);
    }

    [Theory]
    [InlineData(0f, 0f, false, 0f, 9f)]
    [InlineData(.5f, 0f, true, .5f, 9f)]
    [InlineData(3f, 4f, true, 1f, 4f)]
    public void DepthOfFieldIsAPartOfTheOutputPassOnlyWhenAsked(float strength, float focus, bool added, float written, float distance)
    {
        var scene = TestScenes.Box();
        var drawn = WebGpuRenderer.DrawnScene(scene, true, out _);
        var builder = new FrameBuilder(drawn, new GpuResources(drawn, scene.Water), scene);
        var words = builder.Build(new OrbitCamera { Target = Vector3.Zero, Radius = 9, Beta = 1.05f, Far = 200 }, 1.5f,
            new SceneLighting { Environment = null, DepthOfField = strength, FocusDistance = focus });
        var p = new PacketReader(words);
        Assert.Equal(added, (p.Passes[^1][17] & PassGraph.AddDepthOfField) != 0);
        Assert.Equal(written, p.Words[p.Header(0) + GlobalsLayout.Debug + 3]);
        Assert.Equal(distance, p.Words[p.Header(0) + GlobalsLayout.FogParams + 3]);
    }

    [Fact]
    public void AnOpaqueSceneWithoutBloomIsShadowsOpaqueAndOutput()
    {
        var p = Frame(TestScenes.Box(), new SceneLighting { Environment = null, Bloom = 0, AmbientOcclusion = 0 });
        var passes = p.Passes;
        Assert.Equal([PassGraph.DrawPass, PassGraph.DrawPass, PassGraph.DrawPass, PassGraph.DrawPass, PassGraph.Output], passes.Select(e => e[0]).ToArray());
        var opaque = passes[^2];
        Assert.Equal((uint)RenderPassKind.Opaque, opaque[1]);
        Assert.Equal(PassGraph.DiscardMultisampled, opaque[4]);
        Assert.Equal(FrameBuilder.DepthClear, BitConverter.UInt32BitsToSingle(opaque[8]));
        Assert.All(passes[..3], e =>
        {
            Assert.Equal((PassGraph.CascadeLayer, PassGraph.ShadowGroup, PassGraph.ShadowPassGroup, PassGraph.CascadeShadowPipelines), (e[5], e[9], e[10], e[12]));
            Assert.Equal(1f, BitConverter.UInt32BitsToSingle(e[8]));
        });
        Assert.Equal([0u, 1, 2], passes[..3].Select(e => e[6]).ToArray());
    }
}

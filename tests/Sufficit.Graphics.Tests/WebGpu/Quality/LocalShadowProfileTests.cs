using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// C25: the mobile local-shadow profile. On a mobile GPU the quality caps the spot and point-light shadow budgets and map
/// sizes and builds the scene module with a four-tap filter; the desktop keeps the lighting's values and 16 taps.
/// </summary>
public class LocalShadowProfileTests
{
    private static readonly string[] F16 = ["shader-f16"];

    // Three spot lamps over crates and two lanterns (point lights).
    private static Scene Plaza()
    {
        var scene = WebGpuSpotShadowTests.Lamps((new(-4, 5, 0), 100), (new(4, 5, 0), 100), (new(0, 5, -4), 100));
        foreach (var x in new[] { -2f, 2f })
        {
            var globe = scene.Add(new Node("globe") { Translation = new(x, 1.5f, 2), Mesh = MeshBuilder.ToMesh("globe", MeshBuilder.Sphere(.15f, 12, 6)) });
            globe.AddChild(new Node("flame") { Light = new Light { Kind = LightKind.Point, Intensity = 20, Range = 8 } });
        }
        return scene;
    }

    private static PacketReader Frame(Scene scene, RenderQuality? quality, SceneLighting lighting) =>
        new(new FrameBuilder(scene, new GpuResources(scene)) { Quality = quality }.Build(new OrbitCamera { Radius = 16, Beta = 1.1f }, 1, lighting));

    [Fact]
    public void TheMobileProfileCapsLocalShadows()
    {
        var mobile = RenderQualityDecision.Decide(new WebGpuViewOptions(), "arm bifrost", F16);
        Assert.Equal((2, 1, 512, 256, 4), (mobile.MaxSpotShadows, mobile.MaxPointShadows, mobile.MaxSpotShadowMapSize, mobile.MaxPointShadowMapSize, mobile.LocalShadowTaps));
        Assert.EndsWith(", local shadows 2 spot x512 1 point x256 PCF 4", mobile.Summary, StringComparison.Ordinal);
        var desktop = RenderQualityDecision.Decide(new WebGpuViewOptions(), "amd rdna-2", F16);
        Assert.Equal((8, 4, 0, 0, 16), (desktop.MaxSpotShadows, desktop.MaxPointShadows, desktop.MaxSpotShadowMapSize, desktop.MaxPointShadowMapSize, desktop.LocalShadowTaps));
        Assert.DoesNotContain("local shadows", desktop.Summary, StringComparison.Ordinal);
        // Overrides on either class; tap counts other than 16 and 4 round to one of them.
        var custom = RenderQualityDecision.Decide(new WebGpuViewOptions { Mobile = new MobileQuality { SpotShadows = 0, PointShadows = 4, SpotShadowMapSize = 0, LocalShadowTaps = 16 } },
            "arm bifrost", F16);
        Assert.Equal((0, 4, 0, 16), (custom.MaxSpotShadows, custom.MaxPointShadows, custom.MaxSpotShadowMapSize, custom.LocalShadowTaps));
        Assert.Equal(4, RenderQualityDecision.Decide(new WebGpuViewOptions { LocalShadowTaps = 2 }, "amd", null).LocalShadowTaps);
        Assert.Equal(16, RenderQualityDecision.Decide(new WebGpuViewOptions { LocalShadowTaps = 9 }, "amd", null).LocalShadowTaps);
        Assert.Equal(16, RenderQualityDecision.Decide(new WebGpuViewOptions { Mobile = null }, "arm bifrost", null).LocalShadowTaps);
    }

    [Fact]
    public void TheFrameTakesTheCappedBudgetsAndSizes()
    {
        var scene = Plaza();
        var lighting = new SceneLighting();
        var desktop = Frame(scene, null, lighting);
        Assert.Equal((3, 1024, 4, 12, 512, 12), (desktop.Header(27), desktop.Header(28), desktop.Header(29), desktop.Header(23), desktop.Header(24), desktop.Header(25)));
        var mobile = Frame(scene, RenderQualityDecision.Decide(new WebGpuViewOptions(), "arm bifrost", null), lighting);
        // Two spot passes at 512 texels, one cube (six faces) at 256: the layer capacities follow.
        Assert.Equal((2, 512, 2, 6, 256, 6), (mobile.Header(27), mobile.Header(28), mobile.Header(29), mobile.Header(23), mobile.Header(24), mobile.Header(25)));
        const int G = FrameBuilder.HeaderWords;
        Assert.Equal(1f / 512, mobile.Words[G + GlobalsLayout.SpotShadowParams + 2]);
        Assert.Equal(1f / 256, mobile.Words[G + GlobalsLayout.PointShadowParams + 2]);
        // The lighting's own smaller values win; a disabled kind is not likely either.
        var small = Frame(scene, RenderQualityDecision.Decide(new WebGpuViewOptions(), "arm bifrost", null),
            new SceneLighting { SpotShadows = 1, SpotShadowMapSize = 256, PointShadows = 0 });
        Assert.Equal((1, 256, 0, 0), (small.Header(27), small.Header(28), small.Header(23), small.Header(25)));
        var off = RenderQualityDecision.Decide(new WebGpuViewOptions { Mobile = new MobileQuality { SpotShadows = 0, PointShadows = 0 } }, "arm bifrost", null);
        var none = Frame(scene, off, lighting);
        Assert.Equal(0, none.Header(27) + none.Header(23));
        Assert.Equal(0u, none.U(42) & (uint)ShaderFeatures.LocalShadows);
        Assert.NotEqual(0u, mobile.U(42) & (uint)ShaderFeatures.LocalShadows);
    }

    [Fact]
    public void TheSceneModuleGetsTheChosenFilter()
    {
        // 16 taps is the module as it was: same text, so desktop pipelines and images are unchanged.
        Assert.Same(WgslShaders.Scene, WgslShaders.SceneWith(16, false));
        Assert.Same(WgslShaders.SceneHalf, WgslShaders.SceneWith(16, true));
        Assert.Equal(WgslShaders.Scene, WgslSources.Get("scene", 4, false));
        var four = WgslSources.Get("scene", 4, false, 4);
        Assert.DoesNotContain("poissonDisc", four, StringComparison.Ordinal);
        Assert.Contains("for (var k = 0; k < 16; k++)", WgslShaders.Scene, StringComparison.Ordinal);
        var filter = four[four.IndexOf("fn localFilter", StringComparison.Ordinal)..];
        filter = filter[..filter.IndexOf("\n}", StringComparison.Ordinal)];
        Assert.Equal(5, filter.Split("textureSampleCompareLevel").Length - 1); // the coarse tap and four filter taps
        Assert.DoesNotContain("discard", filter, StringComparison.Ordinal);
        Assert.DoesNotContain("for (", filter, StringComparison.Ordinal);
        Assert.StartsWith("enable f16;", WgslSources.Get("scene", 4, true, 4), StringComparison.Ordinal);
        // Only the scene module changes.
        Assert.Equal(WgslSources.Get("water", 4, false), WgslSources.Get("water", 4, false, 4));
        // The applied options carry the taps to the executor's shaders (Blazor, worker host and reload use the same call).
        var mobile = RenderQualityDecision.Decide(new WebGpuViewOptions(), "arm bifrost", null);
        var applied = RenderQualityDecision.Apply(new WebGpuViewOptions(), mobile);
        Assert.Equal(4, applied.LocalShadowTaps);
        using var json = System.Text.Json.JsonDocument.Parse(ExecutorOptionsJson.Write(applied, 1));
        Assert.Equal(four.Replace("\r\n", "\n"), json.RootElement.GetProperty("shaders").GetProperty("scene").GetString()!.Replace("\r\n", "\n"));
    }
}

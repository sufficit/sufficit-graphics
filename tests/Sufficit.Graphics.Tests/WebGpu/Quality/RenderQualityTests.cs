using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// C23: one decision turns the options and the adapter's facts into the quality in use (device class, MSAA, shadow map
/// size and cascades, bloom levels, pixel ratio, automatic ambient occlusion, half precision, dynamic resolution).
/// </summary>
public class RenderQualityTests
{
    private static readonly string[] F16 = ["shader-f16", "timestamp-query"];

    [Fact]
    public void ADesktopAdapterKeepsTheOptionsAsTheyAre()
    {
        var options = new WebGpuViewOptions();
        var quality = RenderQualityDecision.Decide(options, "amd rdna-2", F16);
        Assert.Equal(new RenderQuality(DeviceClass.Desktop, 4, 2048, 4, 6, 2, AmbientOcclusionQuality.High, false, null), quality);
        var applied = RenderQualityDecision.Apply(options, quality);
        Assert.Equal((4, 2048, 2f, false, null), (applied.SampleCount, applied.ShadowMapSize, applied.MaxPixelRatio, applied.HalfPrecision, applied.DynamicResolution));
        Assert.NotSame(options, applied);
    }

    [Fact]
    public void AMobileAdapterUsesTheMobileProfile()
    {
        var quality = RenderQualityDecision.Decide(new WebGpuViewOptions(), "arm bifrost", F16);
        var m = new MobileQuality();
        Assert.Equal((DeviceClass.Mobile, m.SampleCount, m.ShadowMapSize, m.MaxShadowCascades, m.BloomMips, m.MaxPixelRatio, m.AmbientOcclusion, m.HalfPrecision),
            (quality.DeviceClass, quality.SampleCount, quality.ShadowMapSize, quality.MaxShadowCascades, quality.BloomMips, quality.MaxPixelRatio,
                quality.AmbientOcclusion, quality.HalfPrecision));
        Assert.NotNull(quality.DynamicResolution);
        Assert.StartsWith("mobile, MSAA", quality.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void HalfPrecisionNeedsTheAdapterFeature()
    {
        var wanted = new WebGpuViewOptions { Mobile = new MobileQuality { HalfPrecision = true } };
        Assert.True(RenderQualityDecision.Decide(wanted, "arm bifrost", F16).HalfPrecision);
        Assert.False(RenderQualityDecision.Decide(wanted, "arm bifrost", ["timestamp-query"]).HalfPrecision);
        Assert.False(RenderQualityDecision.Decide(wanted, "arm bifrost", null).HalfPrecision);
        // Off by default on both classes (slower on a Mali-G72, C23).
        Assert.False(RenderQualityDecision.Decide(new WebGpuViewOptions(), "arm bifrost", F16).HalfPrecision);
        Assert.False(RenderQualityDecision.Decide(new WebGpuViewOptions(), "amd rdna-2", F16).HalfPrecision);
        Assert.True(RenderQualityDecision.Decide(new WebGpuViewOptions { HalfPrecision = true }, "amd rdna-2", F16).HalfPrecision);
        Assert.False(RenderQualityDecision.Decide(new WebGpuViewOptions { Mobile = new MobileQuality { HalfPrecision = false } }, "arm bifrost", F16).HalfPrecision);
    }

    [Fact]
    public void OptionsOverrideTheDeviceClassAndTheProfile()
    {
        // Forced classes, whatever the adapter says.
        Assert.Equal(DeviceClass.Desktop, RenderQualityDecision.Decide(new WebGpuViewOptions { DeviceClass = DeviceClass.Desktop }, "arm bifrost", F16).DeviceClass);
        Assert.Equal(DeviceClass.Mobile, RenderQualityDecision.Decide(new WebGpuViewOptions { DeviceClass = DeviceClass.Mobile }, "amd rdna-2", F16).DeviceClass);
        // One property of the profile.
        var custom = RenderQualityDecision.Decide(new WebGpuViewOptions { Mobile = new MobileQuality { ShadowMapSize = 512, DynamicResolution = null } }, "qualcomm adreno-7xx", F16);
        Assert.Equal((512, (DynamicResolution?)null), (custom.ShadowMapSize, custom.DynamicResolution));
        // No profile: the desktop options on a mobile GPU, with the mobile meaning of automatic occlusion.
        var plain = RenderQualityDecision.Decide(new WebGpuViewOptions { Mobile = null, SampleCount = 1 }, "arm valhall", F16);
        Assert.Equal((DeviceClass.Mobile, 1, 2048, 6, AmbientOcclusionQuality.Medium, false), (plain.DeviceClass, plain.SampleCount, plain.ShadowMapSize, plain.BloomMips,
            plain.AmbientOcclusion, plain.HalfPrecision));
    }

    [Fact]
    public void DynamicResolutionSettingsAreKeptInRange()
    {
        var quality = RenderQualityDecision.Decide(new WebGpuViewOptions { DynamicResolution = new DynamicResolution { MinScale = 2, MaxScale = 3, Step = 0 } }, "amd", null);
        Assert.Equal((1f, 1f), (quality.DynamicResolution!.MinScale, quality.DynamicResolution.MaxScale));
        Assert.True(quality.DynamicResolution.Step > 0);
        Assert.Null(RenderQualityDecision.Decide(new WebGpuViewOptions { DynamicResolution = new DynamicResolution { TargetFrameTime = 0 } }, "amd", null).DynamicResolution);
    }

    [Fact]
    public void TheFrameFollowsTheQuality()
    {
        var scene = TestScenes.Box();
        var drawn = WebGpuRenderer.DrawnScene(scene, true, out _);
        var camera = new OrbitCamera { Target = System.Numerics.Vector3.Zero, Radius = 9, Beta = 1.05f, Far = 200 };
        PacketReader Frame(RenderQuality? quality, (int, int) size = default) =>
            new(new FrameBuilder(drawn, new GpuResources(drawn, scene.Water), scene) { Quality = quality, RenderSize = size }
                .Build(camera, 1.5f, new SceneLighting { Environment = null, ShadowCascades = 4 }));
        var desktop = Frame(null);
        Assert.Equal((6, 4, 0, 0), (desktop.Header(22), desktop.Header(21), desktop.Header(43), desktop.Header(44)));
        var mobile = Frame(RenderQualityDecision.Decide(new WebGpuViewOptions(), "arm bifrost", null), (411, 650));
        Assert.Equal((4, 2, 411, 650), (mobile.Header(22), mobile.Header(21), mobile.Header(43), mobile.Header(44)));
    }

    [Fact]
    public void TheWorkerHostGetsTheFeaturesAndTheModuleOfTheDecision()
    {
        using var on = System.Text.Json.JsonDocument.Parse(ExecutorOptionsJson.Write(new WebGpuViewOptions { HalfPrecision = true }, 1));
        Assert.Equal(["shader-f16"], on.RootElement.GetProperty("features").EnumerateArray().Select(e => e.GetString()));
        Assert.StartsWith("enable f16;", on.RootElement.GetProperty("shaders").GetProperty("scene").GetString(), StringComparison.Ordinal);
        using var off = System.Text.Json.JsonDocument.Parse(ExecutorOptionsJson.Write(new WebGpuViewOptions(), 1));
        Assert.Empty(off.RootElement.GetProperty("features").EnumerateArray());
        Assert.DoesNotContain("enable f16", off.RootElement.GetProperty("shaders").GetProperty("scene").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AdapterFactsAreReadWithoutReflection()
    {
        var facts = WebGpuRenderer.ParseAdapterFacts("{\"adapter\":\"arm bifrost\",\"features\":[\"shader-f16\",\"timestamp-query\"]}");
        Assert.Equal("arm bifrost", facts!.Adapter);
        Assert.Equal(["shader-f16", "timestamp-query"], facts.Features!);
        Assert.Null(WebGpuRenderer.ParseAdapterFacts("null"));
        Assert.Null(WebGpuRenderer.ParseAdapterFacts(null));
    }
}

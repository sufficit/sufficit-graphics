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
        Assert.Equal(new RenderQuality(DeviceClass.Desktop, 4, 2048, 4, 6, 2, AmbientOcclusionQuality.High, false, null) { ShadowLightStep = .05f }, quality);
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
        // Header word 45: the canvas scale asked for, in thousandths (0: the full ratio).
        Assert.Equal(0, desktop.Header(45));
        var reduced = new PacketReader(new FrameBuilder(drawn, new GpuResources(drawn, scene.Water), scene) { CanvasScale = .625f }
            .Build(camera, 1.5f, new SceneLighting { Environment = null }));
        Assert.Equal(625, reduced.Header(45));
    }

    [Fact]
    public void TheCanvasRatioFloorReachesTheExecutor()
    {
        var mobile = RenderQualityDecision.Decide(new WebGpuViewOptions(), "arm bifrost", null);
        Assert.Equal(1f, mobile.DynamicResolution!.MinPixelRatio);
        Assert.Contains("dynamic 50-100%, canvas ratio down to 1,", mobile.Summary, StringComparison.Ordinal);
        using var json = System.Text.Json.JsonDocument.Parse(ExecutorOptionsJson.Write(RenderQualityDecision.Apply(new WebGpuViewOptions(), mobile), 1));
        Assert.Equal(1, json.RootElement.GetProperty("minPixelRatio").GetDouble());
        // The desktop has no dynamic resolution by default: the canvas keeps its ratio.
        var desktop = RenderQualityDecision.Decide(new WebGpuViewOptions(), "amd", null);
        using var plain = System.Text.Json.JsonDocument.Parse(ExecutorOptionsJson.Write(RenderQualityDecision.Apply(new WebGpuViewOptions(), desktop), 1));
        Assert.Equal(0, plain.RootElement.GetProperty("minPixelRatio").GetDouble());
        var custom = RenderQualityDecision.Decide(new WebGpuViewOptions { DynamicResolution = new DynamicResolution { MinPixelRatio = 1.5f } }, "amd", null);
        Assert.Equal(1.5f, custom.DynamicResolution!.MinPixelRatio);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ProgressiveTexturesReachTheExecutorThroughTheDecision(bool progressive)
    {
        var options = new WebGpuViewOptions { ProgressiveTextures = progressive };
        var applied = RenderQualityDecision.Apply(options, RenderQualityDecision.Decide(options, "amd", null));
        using var json = System.Text.Json.JsonDocument.Parse(ExecutorOptionsJson.Write(applied, 1));
        Assert.Equal(progressive, json.RootElement.GetProperty("progressiveTextures").GetBoolean());
        Assert.False(new WebGpuViewOptions().ProgressiveTextures);
    }

    [Fact]
    public void TheWorkerHostGetsTheFeaturesAndTheModuleOfTheDecision()
    {
        using var on = System.Text.Json.JsonDocument.Parse(ExecutorOptionsJson.Write(new WebGpuViewOptions { HalfPrecision = true, GpuCulling = false }, 1));
        Assert.Equal(["shader-f16"], on.RootElement.GetProperty("features").EnumerateArray().Select(e => e.GetString()));
        Assert.StartsWith("enable f16;", on.RootElement.GetProperty("shaders").GetProperty("scene").GetString(), StringComparison.Ordinal);
        using var off = System.Text.Json.JsonDocument.Parse(ExecutorOptionsJson.Write(new WebGpuViewOptions { GpuCulling = false }, 1));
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

    // C29: GPU culling needs the adapter's indirect-first-instance; without it (or when turned off) every instance stays on
    // the CPU path, and the executor does not ask for the feature.
    [Fact]
    public void GpuCullingNeedsIndirectFirstInstance()
    {
        var options = new WebGpuViewOptions();
        var with = RenderQualityDecision.Decide(options, "amd rdna-2", ["indirect-first-instance", "timestamp-query"]);
        Assert.True(with.GpuCulling);
        Assert.EndsWith(", GPU culling", with.Summary, StringComparison.Ordinal);
        Assert.False(RenderQualityDecision.Decide(options, "amd rdna-2", ["timestamp-query"]).GpuCulling);
        Assert.False(RenderQualityDecision.Decide(new WebGpuViewOptions { GpuCulling = false }, "amd rdna-2", ["indirect-first-instance"]).GpuCulling);
        Assert.True(RenderQualityDecision.Decide(options, "arm bifrost", ["indirect-first-instance"]).GpuCulling);   // mobile too
        var applied = RenderQualityDecision.Apply(options, RenderQualityDecision.Decide(options, "amd", []));
        using var json = System.Text.Json.JsonDocument.Parse(ExecutorOptionsJson.Write(applied, 1));
        Assert.Empty(json.RootElement.GetProperty("features").EnumerateArray());
        applied = RenderQualityDecision.Apply(options, with);
        using var asked = System.Text.Json.JsonDocument.Parse(ExecutorOptionsJson.Write(applied, 1));
        Assert.Equal(["indirect-first-instance"], asked.RootElement.GetProperty("features").EnumerateArray().Select(e => e.GetString()));
        Assert.Contains("@compute", asked.RootElement.GetProperty("shaders").GetProperty("cull").GetString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, 32, null, 32)]
    [InlineData(1, 16, null, 16)]
    [InlineData(4, 32, 8, 8)]
    public void FogStepsReachTheWorkerOutputModule(int samples, int steps, int? mobileSteps, int expected)
    {
        var options = new WebGpuViewOptions { FogSteps = steps, Mobile = new MobileQuality { SampleCount = samples, FogSteps = mobileSteps } };
        var quality = RenderQualityDecision.Decide(options, "arm bifrost", null);
        Assert.Equal(expected, quality.FogSteps);
        using var json = System.Text.Json.JsonDocument.Parse(ExecutorOptionsJson.Write(RenderQualityDecision.Apply(options, quality), 1));
        var source = json.RootElement.GetProperty("shaders").GetProperty("output").GetString();
        var reference = WgslSources.Get("output", samples).Replace("let steps = 32;", $"let steps = {expected};", StringComparison.Ordinal);
        Assert.Equal(reference, source);
        Assert.Contains($"let steps = {expected};", source, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, null, 1)]
    [InlineData(2, null, 2)]
    [InlineData(1, 2, 2)]
    public void FogScaleFollowsTheDeviceClass(int scale, int? mobileScale, int mobile)
    {
        var options = new WebGpuViewOptions { FogScale = scale, Mobile = new MobileQuality { FogScale = mobileScale } };
        var quality = RenderQualityDecision.Decide(options, "arm bifrost", null);
        Assert.Equal(mobile, quality.FogScale);
        Assert.Equal(mobile, RenderQualityDecision.Apply(options, quality).FogScale);
        Assert.Equal(scale, RenderQualityDecision.Decide(options, "nvidia pascal", null).FogScale);
        Assert.Throws<ArgumentOutOfRangeException>(() => new WebGpuViewOptions { FogScale = 3 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new MobileQuality { FogScale = 0 });
    }

    [Fact]
    public void FogStepCountIsValidatedOnAssignment()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new WebGpuViewOptions { FogSteps = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new MobileQuality { FogSteps = 12 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new Sufficit.Graphics.WebGpu.Native.NativeRendererOptions { FogSteps = 24 });
    }
}

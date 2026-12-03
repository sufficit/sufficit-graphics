using Sufficit.Graphics.Viewer;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// The viewer's query options, which the main-thread page and the rendering worker (worker=1) both apply with
/// <see cref="ViewerOptions"/>: the same address gives the same renderer options and quality on either path.
/// </summary>
public sealed class ViewerOptionsTests
{
    [Fact]
    public void TheQueryIsReadWithUnescapedValuesAndKeysWithoutValues()
    {
        var query = ViewerOptions.ParseQuery("http://localhost/?model=models%2FDamaged%20Helmet.glb&still&dpr=1&worker=1");
        Assert.Equal("models/Damaged Helmet.glb", query["model"]);
        Assert.Equal("", query["still"]);
        Assert.Equal("1", query["dpr"]);
        Assert.Equal("1", query["worker"]);
        Assert.Empty(ViewerOptions.ParseQuery("http://localhost/"));
    }

    [Fact]
    public void QualityOptionsApplyToBothDeviceClasses()
    {
        var options = new WebGpuViewOptions();
        ViewerOptions.Apply(options, ViewerOptions.ParseQuery(
            "http://x/?dynres=0&dpr=1&skyq=low&terrainq=medium&device=mobile&msaa=1&labels=1&budget=64&gputiming=0&cascadeinterval=3&taps=4&fogsteps=16"));
        Assert.Null(options.DynamicResolution);
        Assert.Null(options.Mobile!.DynamicResolution);
        Assert.Equal(1, options.MaxPixelRatio);
        Assert.Equal(1, options.Mobile.MaxPixelRatio);
        Assert.Equal(SkyQuality.Low, options.SkyQuality);
        Assert.Equal(SkyQuality.Low, options.Mobile.SkyQuality);
        Assert.Equal(TerrainQuality.Medium, options.Mobile.TerrainQuality);
        Assert.Equal(DeviceClass.Mobile, options.DeviceClass);
        Assert.Equal(1, options.SampleCount);
        Assert.Equal(1, options.Mobile.SampleCount);
        Assert.Equal(3, options.Mobile.ShadowCascadeInterval);
        Assert.Equal(4, options.Mobile.LocalShadowTaps);
        Assert.Equal(16, RenderQualityDecision.Decide(options, "arm | bifrost", []).FogSteps);
        Assert.True(options.Labels);
        Assert.False(options.GpuTiming);
        Assert.Equal(64L * 1048576, options.MemoryBudget);
    }

    [Fact]
    public void TheFidelityPresetRendersTheScenarioExactly()
    {
        var options = new WebGpuViewOptions();
        ViewerOptions.Apply(options, ViewerOptions.ParseQuery("http://x/?preset=fidelity&f16=1&dynres=20"));
        Assert.False(options.Ground);
        Assert.Null(options.Mobile);
        Assert.Null(options.DynamicResolution);
        Assert.False(options.HalfPrecision);
    }

    [Theory]
    [InlineData("demo=forest&count=100")]
    [InlineData("dynres=24&minscale=0.4&minratio=1.5&skyq=medium&fogsteps=8")]
    [InlineData("preset=fidelity")]
    [InlineData("shadowsize=1024&sshadows=1&pshadows=0&maxlights=4&dynshadow=20&lightstep=0.2")]
    public void ThePageAndTheWorkerDecideTheSameQuality(string query)
    {
        // Each path builds its own options from the address (Index.razor and ViewerWorker.Start).
        var (page, worker) = (new WebGpuViewOptions(), new WebGpuViewOptions());
        ViewerOptions.Apply(page, ViewerOptions.ParseQuery($"http://x/?{query}"));
        ViewerOptions.Apply(worker, ViewerOptions.ParseQuery($"http://x/?{query}&worker=1"));
        string[] features = ["timestamp-query", "shader-f16"];
        foreach (var adapter in new[] { "nvidia | geforce", "arm | bifrost" })
        {
            var (a, b) = (RenderQualityDecision.Decide(page, adapter, features), RenderQualityDecision.Decide(worker, adapter, features));
            // DynamicResolution is a class: compare its settings, and the rest of the record without it.
            Assert.Equal(a with { DynamicResolution = null }, b with { DynamicResolution = null });
            Assert.Equal((a.DynamicResolution?.TargetFrameTime, a.DynamicResolution?.MinScale, a.DynamicResolution?.MinPixelRatio),
                (b.DynamicResolution?.TargetFrameTime, b.DynamicResolution?.MinScale, b.DynamicResolution?.MinPixelRatio));
            Assert.Equal(a.Summary, b.Summary);
        }
    }
}

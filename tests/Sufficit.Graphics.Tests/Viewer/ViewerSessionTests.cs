using Sufficit.Graphics.Formats.Gltf;
using Sufficit.Graphics.Viewer;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// <see cref="ViewerSession"/>: the scene, demos and status line the viewer's page and its rendering worker (worker=1) share,
/// so a query shows the same scene on either path.
/// </summary>
public sealed class ViewerSessionTests
{
    private static ViewerSession Session(string query) => new() { Query = ViewerOptions.ParseQuery($"http://localhost/?{query}") };

    // A GLB at models/box.glb.
    private static HttpClient Http() =>
        new(new StaticSiteHandler(new() { ["/models/box.glb"] = GltfWriter.ToGlb(TestScenes.Everything()) })) { BaseAddress = new Uri("http://localhost/") };

    [Fact]
    public async Task ACrowdWithNamesHasOneAnnotationPerCharacter()
    {
        var session = Session("demo=crowd&count=12&names=1");
        await session.InitializeAsync(Http(), "http://localhost/?demo=crowd&count=12&names=1");
        Assert.NotNull(session.Crowd?.Crowd);
        Assert.Equal(12, session.Scene!.Annotations.Count);
        Assert.Equal("crowd: 12 characters", session.Status);
        Assert.Null(session.Demo);
    }

    [Fact]
    public async Task DemosAddTheirEnvironmentIntensityToTheQuery()
    {
        var session = Session("demo=glass");
        await session.InitializeAsync(Http(), "http://localhost/?demo=glass");
        Assert.Equal("0.35", session.Query["envint"]);
        Assert.Equal("glass", session.Status);
    }

    [Fact]
    public async Task AModelIsFetchedRelativeToThePageAndAnnotated()
    {
        var session = Session("model=models/box.glb&annotations=1&radius=3");
        await session.InitializeAsync(Http(), "http://localhost/?model=models/box.glb&annotations=1&radius=3");
        Assert.Null(session.Error);
        Assert.NotNull(session.Scene);
        Assert.Null(session.Demo);
        Assert.NotEmpty(session.Scene!.Annotations);
        Assert.StartsWith("box.glb: parsed in C# in ", session.Status);
        Assert.Contains("annotations", session.Status);
        Assert.False(session.FrameOnLoad);
        session.AnnotationClicked(session.Scene.Annotations[0]);
        Assert.Same(session.Scene.Annotations[0], session.Note);
        Assert.Equal($"annotation {session.Scene.Annotations[0].Name}", session.PickedText);
        session.AnnotationClicked(session.Scene.Annotations[0]);
        Assert.Null(session.Note);
    }

    [Fact]
    public async Task AMissingModelFallsBackToTheBalanceDemo()
    {
        // As the page always did: the balance demo replaces the failed load and clears its message.
        var session = Session("model=models/missing.glb");
        await session.InitializeAsync(Http(), "http://localhost/?model=models/missing.glb");
        Assert.Null(session.Error);
        Assert.NotNull(session.Demo);
        Assert.Same(session.Demo!.Scene, session.Scene);
        Assert.True(session.FrameOnLoad);
    }

    [Fact]
    public async Task FramesWithoutARendererAdvanceTheDemoAndPostNoStatus()
    {
        var session = Session("");
        await session.InitializeAsync(Http(), "http://localhost/");
        for (var i = 0; i < 60; i++) Assert.False(await session.AdvanceAsync(1 / 60.0));
        Assert.Equal(60, session.Frames);
        Assert.Null(session.Renderer);
    }

    [Fact]
    public void TheStatusLineCarriesWhatTheBenchmarksRead()
    {
        var stats = new WebGpuStats("google swiftshader", 22, 30, 4096, Instances: 6, CSharpMs: 1.25, EncodeMs: .5, GpuMs: 1.5,
            Passes: [new PassTiming(RenderPassKind.Opaque, 1, 1), new PassTiming(RenderPassKind.CascadeShadow, 3, .5)],
            RenderScale: .75f, ShadowPasses: new ShadowPassCounts(1, 2));
        var line = ViewerSession.Engine(stats, environmentReady: true, skyHours: null);
        Assert.StartsWith("WebGPU (google swiftshader) · 22 draws · 6 instances · ", line);
        Assert.Contains(" · 4.0 KiB/frame · C# 1.3 ms · JS 0.5 ms · GPU 1.50 ms (opaque 1.00 ms, cascade shadow 0.50 ms ×3)", line);
        Assert.Contains(" · scale 75%", line);
        Assert.Contains(" · shadow maps 1 drawn, 2 cached", line);
        Assert.EndsWith(" · IBL ready", line);
    }
}

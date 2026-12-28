using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.Viewer;
using Sufficit.Graphics.WebGpu;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// The whole C# frame of <see cref="WebGpuRenderer"/> (weather, sky, the application's callback, scene sync, render size and
/// the packet), as <c>FrameExports.Frame</c> runs it on a page and in a worker host (worker=1): steady frames allocate
/// nothing. <see cref="FrameAllocationTests"/> covers the packet alone.
/// </summary>
[Collection(MemoryCollection.Name)]
public sealed class RendererFrameAllocationTests(ITestOutputHelper output)
{
    // Loads the scene, completes the uploads on the asynchronous path, then measures synchronous frames: the least of three rounds.
    private static async Task<long> BytesPerFrame(WebGpuRenderer renderer, Scene scene, int frames = 30)
    {
        await renderer.LoadAsync(scene);
        for (var i = 0; i < 10; i++)
            if (renderer.TryFrame(1 / 60.0, 640, 440, false) < 0) await renderer.FrameCallbacks.OnFrame(1 / 60.0, 640, 440);
        var least = long.MaxValue;
        for (var round = 0; round < 3; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < frames; i++) Assert.True(renderer.TryFrame(1 / 60.0, 640, 440, false) >= 0);
            least = Math.Min(least, (GC.GetAllocatedBytesForCurrentThread() - before) / frames);
        }
        return least;
    }

    [Fact]
    public async Task SteadyRendererFramesAllocateNothing()
    {
        var renderer = WebGpuRenderer.Create(new FakeExecutorChannel(), onFrame: _ => ValueTask.CompletedTask);
        var changes = 0;
        renderer.RenderScaleChanged += _ => changes++;
        renderer.FrameCallbacks.OnRenderScaleChanged(640, 440, 640, 440, 1, true);
        var bytes = await BytesPerFrame(renderer, GlassDemo.Create());
        Assert.Equal(1, changes);
        output.WriteLine($"glass demo: {bytes} bytes allocated per frame");
        Assert.Equal(0, bytes);
    }

    [Fact]
    public async Task StatsTellTheSynchronousFrameTimeAndTheFramesThatWaited()
    {
        var wait = false;
        // Held until the test releases it: a yield may finish before the renderer looks at the task.
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var renderer = WebGpuRenderer.Create(new FakeExecutorChannel(), onFrame: async _ => { if (wait) await release.Task; });
        await BytesPerFrame(renderer, GlassDemo.Create());
        var steady = await renderer.StatsAsync();
        Assert.True(steady.FrameMs > 0);
        wait = true;
        Assert.Equal(-1, renderer.TryFrame(1 / 60.0, 640, 440, false));
        release.SetResult();
        await renderer.FrameCallbacks.OnFrame(1 / 60.0, 640, 440);
        var waited = await renderer.StatsAsync();
        Assert.Equal(steady.AsyncFrames + 1, waited.AsyncFrames);
        // A frame that waits is counted, not timed.
        Assert.Equal(steady.FrameMs, waited.FrameMs);
    }

    [Fact]
    public async Task StatsTellTheRebuildsAndTheWaitOfANewMesh()
    {
        // A transport without synchronous calls: the new mesh has to be awaited.
        var renderer = WebGpuRenderer.Create(new FakeExecutorChannel { Synchronous = false }, onFrame: _ => ValueTask.CompletedTask);
        var scene = GlassDemo.Create();
        await BytesPerFrame(renderer, scene);
        var before = await renderer.StatsAsync();
        Assert.True(renderer.TryFrame(1 / 60.0, 640, 440, false) >= 0);
        var steady = await renderer.StatsAsync();
        // A steady frame neither rebuilds nor waits.
        Assert.Equal((before.Rebuilds, before.RebuildMs, before.AsyncWaitMs), (steady.Rebuilds, steady.RebuildMs, steady.AsyncWaitMs));
        scene.Add(new Node("crate") { Mesh = MeshBuilder.ToMesh("crate", MeshBuilder.Box(Vector3.One)) });
        Assert.Equal(-1, renderer.TryFrame(1 / 60.0, 640, 440, false));
        await renderer.FrameCallbacks.OnFrame(1 / 60.0, 640, 440);
        var added = await renderer.StatsAsync();
        // Rebuilt once, although both paths looked at the scene.
        Assert.Equal(steady.Rebuilds + 1, added.Rebuilds);
        Assert.True(added.RebuildMs > steady.RebuildMs);
        var rebuild = added.Rebuild;
        Assert.Equal(added.RebuildMs, rebuild.Resources + rebuild.Release + rebuild.Sets + rebuild.Parts, 6);
        Assert.True(steady.ScanMs > 0);
        Assert.Equal(steady.AsyncFrames + 1, added.AsyncFrames);
        Assert.True(added.AsyncWaitMs > steady.AsyncWaitMs);
        // The stages explain the whole wait, and the new mesh is one of them.
        var wait = added.Wait;
        Assert.True(wait.Meshes > steady.Wait.Meshes);
        Assert.Equal(added.AsyncWaitMs, wait.Start + wait.Callback + wait.Environment + wait.Reload + wait.Textures + wait.Materials
            + wait.Meshes + wait.Pipelines + wait.Other, tolerance: 1e-6);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MeshesAddedAndRemovedOnlyLeaveTheSynchronousFrameWhenTheyMust(bool synchronous)
    {
        var executor = new FakeExecutorChannel { Synchronous = synchronous };
        var renderer = WebGpuRenderer.Create(executor, onFrame: _ => ValueTask.CompletedTask);
        var scene = GlassDemo.Create();
        static Node Crate(string name) => new(name) { Mesh = MeshBuilder.ToMesh(name, MeshBuilder.Box(Vector3.One)) };
        // The first crate may bring its pipeline along, which is awaited on either transport.
        var first = Crate("first");
        scene.Add(first);
        await BytesPerFrame(renderer, scene);
        var waited = (await renderer.StatsAsync()).AsyncFrames;

        // The load itself calls the executor directly where it can.
        Assert.Equal(synchronous, executor.MeshesCreated.Count > 0);
        Assert.Equal(synchronous, executor.MaterialsCreated.Count > 0);
        Assert.Equal(executor.MeshesCreated.Distinct(), executor.MeshesCreated);
        executor.MeshesCreated.Clear();

        scene.Add(Crate("second"));
        if (renderer.TryFrame(1 / 60.0, 640, 440, false) < 0) await renderer.FrameCallbacks.OnFrame(1 / 60.0, 640, 440);
        Assert.True(scene.Nodes.Remove(first));
        if (renderer.TryFrame(1 / 60.0, 640, 440, false) < 0) await renderer.FrameCallbacks.OnFrame(1 / 60.0, 640, 440);

        Assert.Equal(synchronous ? 0 : 2, (await renderer.StatsAsync()).AsyncFrames - waited);
        Assert.Equal(synchronous ? 1 : 0, executor.MeshesCreated.Count);
        Assert.Equal(synchronous ? 1 : 0, executor.MeshesReleased.Count);
        // Sent once: the next frame has nothing pending.
        Assert.True(renderer.TryFrame(1 / 60.0, 640, 440, false) >= 0);
        Assert.Equal(synchronous ? 1 : 0, executor.MeshesCreated.Count);
        Assert.Equal(synchronous ? 1 : 0, executor.MeshesReleased.Count);
    }

    // A streamed ground block: a mesh with its own material over a texture painted in C#.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ABlockWithItsOwnRawTextureOnlyLeavesTheSynchronousFrameWhenItMust(bool synchronous)
    {
        var executor = new FakeExecutorChannel { Synchronous = synchronous };
        var renderer = WebGpuRenderer.Create(executor, onFrame: _ => ValueTask.CompletedTask);
        var scene = GlassDemo.Create();
        static Node Block(string name, byte shade)
        {
            var image = Sufficit.Graphics.Assets.Image.FromPixels(1, 1, new byte[] { shade, shade, shade, 255 }, name: name);
            var box = MeshBuilder.Box(Vector3.One);
            box.Material = new Sufficit.Graphics.Assets.Material
            {
                Name = name,
                BaseColorTexture = new Sufficit.Graphics.Assets.TextureReference { Texture = new Sufficit.Graphics.Assets.Texture { Name = name, Image = image } },
            };
            return new(name) { Mesh = MeshBuilder.ToMesh(name, box) };
        }
        // The first block brings the pipeline of a textured material along.
        scene.Add(Block("first", 40));
        await BytesPerFrame(renderer, scene);
        var waited = (await renderer.StatsAsync()).AsyncFrames;

        executor.TexturesCreated.Clear();
        executor.MaterialsCreated.Clear();
        executor.MeshesCreated.Clear();

        scene.Add(Block("second", 80));
        if (renderer.TryFrame(1 / 60.0, 640, 440, false) < 0) await renderer.FrameCallbacks.OnFrame(1 / 60.0, 640, 440);

        // Sent once: the next frame has nothing pending.
        Assert.True(renderer.TryFrame(1 / 60.0, 640, 440, false) >= 0);
        Assert.Equal(synchronous ? 0 : 1, (await renderer.StatsAsync()).AsyncFrames - waited);
        Assert.Equal(synchronous ? 1 : 0, executor.TexturesCreated.Count);
        Assert.Equal(synchronous ? 1 : 0, executor.MaterialsCreated.Count);
        Assert.Equal(synchronous ? 1 : 0, executor.MeshesCreated.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AMaterialEditedEveryFrameAdvancesTheApplicationOncePerFrame(bool synchronous)
    {
        var executor = new FakeExecutorChannel { Synchronous = synchronous };
        Sufficit.Graphics.Assets.Material? edited = null;
        var advanced = 0;
        var renderer = WebGpuRenderer.Create(executor, onFrame: _ =>
        {
            advanced++;
            // Neither value is the floor's own .7: the first edit has to change something too.
            if (edited is not null) edited.RoughnessFactor = .3f + advanced % 2 * .5f;
            return ValueTask.CompletedTask;
        });
        var scene = GlassDemo.Create();
        await BytesPerFrame(renderer, scene);
        edited = scene.Nodes.SelectMany(node => node.Mesh?.Primitives ?? []).Select(part => part.Material).First(material => material is not null);
        var waited = (await renderer.StatsAsync()).AsyncFrames;
        advanced = 0;
        for (var i = 0; i < 10; i++)
            if (renderer.TryFrame(1 / 60.0, 640, 440, false) < 0) await renderer.FrameCallbacks.OnFrame(1 / 60.0, 640, 440);
        Assert.Equal(10, advanced);
        Assert.Equal(synchronous ? 0 : 10, (await renderer.StatsAsync()).AsyncFrames - waited);
        Assert.Equal(synchronous ? 10 : 0, executor.MaterialUpdates);
    }

    [Fact]
    public async Task TheViewerSessionFrameAllocatesNothingWhileTheStatusLineHolds()
    {
        // The viewer's frame callback on either path (Index.razor and ViewerWorker): demos advance, the status line waits.
        var session = new ViewerSession { Query = ViewerOptions.ParseQuery("http://localhost/?demo=glass&still=1") };
        await session.InitializeAsync(new HttpClient(), "http://localhost/?demo=glass&still=1");
        // As Index.razor and ViewerWorker call it: no async method on a frame without a new status line.
        Action shown = () => { };
        var renderer = WebGpuRenderer.Create(new FakeExecutorChannel(), onFrame: seconds => ViewerSession.WhenStatus(session.AdvanceAsync(seconds), shown));
        session.Renderer = renderer;
        session.StatusPaused = true;
        var bytes = await BytesPerFrame(renderer, session.Scene!);
        output.WriteLine($"viewer session, glass demo: {bytes} bytes allocated per frame");
        Assert.Equal(0, bytes);
    }
}

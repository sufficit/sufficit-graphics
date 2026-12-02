using Sufficit.Graphics.Assets;
using Sufficit.Graphics.WebGpu;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>The frame builder runs every frame on single-threaded WebAssembly: steady frames must not feed the collector.</summary>
public class FrameAllocationTests(ITestOutputHelper output)
{
    // The least of three measurements: tiered compilation can allocate on this thread while a hot method is promoted
    // (seen as a few hundred bytes per frame on the macOS runner), which is not the frame builder's doing.
    internal static long BytesPerFrame(Scene scene, OrbitCamera camera, SceneLighting lighting, int frames = 20)
    {
        var builder = new FrameBuilder(scene, new GpuResources(scene, scene.Water));
        for (var i = 0; i < 5; i++) builder.BuildPacket(camera, 1.5f, lighting);
        var least = long.MaxValue;
        for (var round = 0; round < 3; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < frames; i++) builder.BuildPacket(camera, 1.5f, lighting);
            least = Math.Min(least, (GC.GetAllocatedBytesForCurrentThread() - before) / frames);
        }
        return least;
    }

    [Fact]
    public void SteadyForestFramesAllocateAlmostNothing()
    {
        var bytes = BytesPerFrame(TestScenes.Forest(2000), new OrbitCamera { Target = new(0, 1, 0), Radius = 25, Beta = 1.2f, Far = 500 },
            new SceneLighting { Environment = null });
        output.WriteLine($"2000 trees: {bytes} bytes allocated per frame");
        Assert.InRange(bytes, 0, 4096);
    }

    [Fact]
    public void SteadyFramesWithRawTexturesAllocateNothing()
    {
        // C34: raw images are watched every frame (one version comparison each); nothing changes, nothing is allocated.
        var scene = TestScenes.Forest(200);
        for (var i = 0; i < 16; i++)
        {
            var material = new Material { BaseColorTexture = new TextureReference { Texture = new Texture { Image = Image.FromPixels(32, 32, new byte[32 * 32 * 4]) } } };
            scene.Add(new Node($"chunk {i}") { Mesh = Geometry.MeshBuilder.ToMesh("chunk", Geometry.MeshBuilder.Grid(8, 8, 8, material)), Translation = new(i * 8, 0, 0) });
        }
        var bytes = BytesPerFrame(scene, new OrbitCamera { Target = new(0, 1, 0), Radius = 25, Beta = 1.2f, Far = 500 }, new SceneLighting { Environment = null });
        output.WriteLine($"200 trees and 16 raw-textured chunks: {bytes} bytes allocated per frame");
        Assert.Equal(0, bytes);
    }
}

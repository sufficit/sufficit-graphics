using System.Diagnostics;
using System.Runtime.InteropServices;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

public class FrameBenchmarkTests(ITestOutputHelper output)
{
    // A forest-like scene: many nodes sharing two meshes and two materials, spread beyond the view.
    internal static Scene Forest(int count)
    {
        var scene = new Scene();
        var bark = new Material { Name = "bark" };
        var leaves = new Material { Name = "leaves", BaseColorFactor = new(.2f, .6f, .2f, 1) };
        var trunk = MeshBuilder.ToMesh("trunk", MeshBuilder.Capsule(.2f, 2, material: bark));
        var crown = MeshBuilder.ToMesh("crown", MeshBuilder.Sphere(1, 16, 8, leaves));
        var side = (int)Math.Ceiling(Math.Sqrt(count));
        for (var i = 0; i < count; i++)
        {
            var tree = scene.Add(new Node($"tree{i}") { Translation = new((i % side - side / 2) * 4, 0, (i / side - side / 2) * 4), Mesh = trunk });
            tree.AddChild(new Node("crown") { Translation = new(0, 2.5f, 0), Mesh = crown });
        }
        return scene;
    }

    private static int FirstFrameBytes;

    private static (int Draws, int Objects, int ShadowDraws, double Milliseconds) Measure(Scene scene, OrbitCamera camera)
    {
        var builder = new FrameBuilder(scene, new GpuResources(scene));
        var lighting = new SceneLighting { Environment = null };
        var firstBytes = builder.Build(camera, 1.5f, lighting).Length; // warm-up, every slot is new
        FirstFrameBytes = firstBytes;
        var clock = Stopwatch.StartNew();
        byte[] packet = [];
        for (var i = 0; i < 20; i++) packet = builder.Build(camera, 1.5f, lighting);
        var words = MemoryMarshal.Cast<byte, uint>(packet);
        return ((int)words[1], (int)words[2], (int)words[5], clock.Elapsed.TotalMilliseconds / 20);
    }

    [Fact]
    public void ForestFrame()
    {
        var scene = Forest(2000);
        var camera = new OrbitCamera { Target = new(0, 1, 0), Radius = 25, Beta = 1.2f, Far = 500 };
        var (draws, objects, shadows, ms) = Measure(scene, camera);
        output.WriteLine($"2000 trees: {draws} draws, {objects} objects re-sent, {shadows} shadow draws, {ms:0.00} ms per frame build, " +
            $"first packet {FirstFrameBytes / 1024.0:0} KiB");
        Assert.True(draws > 0);
    }
}

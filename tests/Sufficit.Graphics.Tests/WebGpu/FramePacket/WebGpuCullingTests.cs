using Sufficit.Graphics.Viewer;
using Sufficit.Graphics.WebGpu;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C29: what C# sends for GPU-culled instance sets: header words 46 to 51, the set entries, the indirect argument records,
// the indirect draws in the main and shadow lists, and the instance records uploaded in runs.
public class WebGpuCullingTests(ITestOutputHelper output)
{
    private static readonly OrbitCamera Camera = new() { Target = new(0, 0, 0), Radius = 30, Beta = 1.2f, Far = 400 };
    private static readonly SceneLighting Lighting = new() { Environment = null };

    private static FrameBuilder Builder(Scene scene, bool gpu = true, int perFrame = 1 << 17) =>
        new(scene, new GpuResources(scene)) { GpuCulling = gpu, CulledSets = { RecordsPerFrame = perFrame } };

    // Sections after the pass graph, as the executors find them.
    private static (int Sets, int Args, int Records) Offsets(PacketReader p) =>
        (p.Length, p.Length + p.Header(46) * p.Header(47), p.Length + p.Header(46) * p.Header(47) + p.Header(48) * GpuInstanceSets.ArgsWords);

    [Fact]
    public void LargeSetsGoToTheGpuAndSmallOnesStayOnTheCpu()
    {
        var scene = MeadowDemo.Create(5000);                 // 5,000 clumps (one primitive) and 6 trees (two primitives)
        Assert.Equal(6, scene.Nodes[1].Instances!.Count);
        var p = new PacketReader(Builder(scene).Build(Camera, 1.5f, Lighting));
        Assert.Equal(1, p.Header(46));                       // one set: the grass
        Assert.Equal(GpuInstanceSets.SetWords, p.Header(47));
        Assert.Equal(2, p.Header(48));                       // its main and shadow lists
        Assert.Equal(8192, p.Header(50));                    // records for 5,000 instances, a power of two
        Assert.Equal(1, p.Header(51));                       // uploaded in one run
        Assert.Equal(GpuInstanceSets.Indirect, p.Draws(4).Single(c => c == GpuInstanceSets.Indirect));
        // The trees are draw items: their instances are counted in C#, the grass is not.
        Assert.InRange(p.Header(7), 1, 12);
        var (sets, args, records) = Offsets(p);
        var entry = Enumerable.Range(0, p.Header(47)).Select(i => p.U(sets + i)).ToArray();
        Assert.Equal([0u, 5000u], entry[..2]);              // first record, instances
        Assert.Equal(3u, entry[3]);                          // main and shadow lists
        var (main, shadow) = ((int)entry[4], (int)entry[6]);
        Assert.Equal(p.Header(19), main);                    // the culling pass's regions follow the instance list sent
        Assert.Equal(main + 5000, shadow);
        Assert.Equal(shadow + 5000, p.Header(49));
        Assert.Equal(MeadowDemo.GrassDistance, p.Words[sets + 12]);
        Assert.Equal(MeadowDemo.GrassFade, p.Words[sets + 13]);
        Assert.Equal(Lighting.ShadowDistance, p.Words[sets + 14]);
        // Argument records: index count, no instances yet, first index, base vertex, first instance (the region).
        var indexCount = (uint)scene.Nodes[0].Mesh!.Primitives[0].Indices!.Length;
        Assert.Equal([indexCount, 0u, 0u, 0u, (uint)main], Enumerable.Range(0, 5).Select(i => p.U(args + i)));
        Assert.Equal([indexCount, 0u, 0u, 0u, (uint)shadow], Enumerable.Range(5, 5).Select(i => p.U(args + i)));
        // The first run: record 0, 5,000 records of 12 floats, the first the world matrix of instance 0.
        Assert.Equal([0u, 5000u], new[] { p.U(records), p.U(records + 1) });
        var m = scene.Nodes[0].Instances!.Matrix(0);
        Assert.Equal([m.M11, m.M12, m.M13, m.M41], p.Words[(records + 2)..(records + 6)]);
        Assert.Equal(records + 2 + 5000 * 12, p.Words.Length);
        // The culling pass runs first, then every shadow pass draws the shadow list once.
        Assert.Equal(PassGraph.Cull, p.Passes[0][0]);
        Assert.Equal((uint)RenderPassKind.Culling, p.Passes[0][1]);
        Assert.Equal(1u, p.Passes[0][17]);
        var shadowDraws = p.ShadowPasses;
        Assert.True(shadowDraws > 0);
    }

    [Fact]
    public void WithoutGpuCullingEveryInstanceIsADrawItem()
    {
        var scene = MeadowDemo.Create(5000);
        var p = new PacketReader(Builder(scene, gpu: false).Build(Camera, 1.5f, Lighting));
        Assert.Equal(0, p.Header(46));
        Assert.Equal(0, p.Header(50));
        Assert.DoesNotContain(GpuInstanceSets.Indirect, p.Draws(4));
        Assert.True(p.Header(7) > 100);                      // the visible clumps within the draw distance, in C#
        Assert.Equal(p.Length, p.Words.Length);
        // Asking for the CPU per node keeps a large set there; asking for the GPU sends a small one.
        var forced = MeadowDemo.Create(500, InstanceCulling.Gpu);
        Assert.Equal(3, new PacketReader(Builder(forced).Build(Camera, 1.5f, Lighting)).Header(46));   // the grass and the trees' two primitives
        var cpu = MeadowDemo.Create(5000, InstanceCulling.Cpu);
        Assert.Equal(0, new PacketReader(Builder(cpu).Build(Camera, 1.5f, Lighting)).Header(46));
    }

    [Fact]
    public void RecordsAreUploadedInRunsAndAgainWhenTheyMove()
    {
        var scene = MeadowDemo.Create(5000);
        var builder = Builder(scene, perFrame: 2000);
        int Runs(out int counted)
        {
            var p = new PacketReader(builder.Build(Camera, 1.5f, Lighting));
            counted = (int)p.U(Offsets(p).Sets + 1);
            return p.Header(51);
        }
        Assert.Equal(1, Runs(out var visible));
        Assert.Equal(2000, visible);                         // the pass culls only what was uploaded
        Assert.Equal(1, Runs(out visible));
        Assert.Equal(4000, visible);
        Assert.Equal(1, Runs(out visible));
        Assert.Equal(5000, visible);
        Assert.Equal(0, Runs(out _));                        // complete: a steady frame uploads nothing
        var instances = scene.Nodes[0].Instances!;
        instances.Set(10, instances.Translation(10) + Vector3.UnitX, instances.Rotation(10), instances.Scale(10));
        Assert.Equal(1, Runs(out visible));                  // moved: uploaded again, the old records draw meanwhile
        Assert.Equal(5000, visible);
        instances.SetVisible(3, false);
        Assert.Equal(1, Runs(out _));
        // A full packet (the executor lost its buffers) uploads everything again.
        Runs(out _); Runs(out _);
        var full = new PacketReader(builder.Build(Camera, 1.5f, Lighting, full: true));
        Assert.Equal(1, full.Header(51));
        Assert.Equal(0u, full.U(Offsets(full).Records));
    }

    [Fact]
    public void SteadyGpuCulledFramesAllocateNothing()
    {
        var scene = MeadowDemo.Create(20000);
        var builder = Builder(scene);
        var camera = new OrbitCamera { Radius = 30, Beta = 1.2f, Far = 400 };
        for (var i = 0; i < 5; i++) builder.BuildPacket(camera, 1.5f, Lighting);
        var least = long.MaxValue;
        for (var round = 0; round < 3; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 20; i++) { camera.Alpha += .01f; builder.BuildPacket(camera, 1.5f, Lighting); }
            least = Math.Min(least, (GC.GetAllocatedBytesForCurrentThread() - before) / 20);
        }
        output.WriteLine($"20,000 GPU-culled clumps, orbiting: {least} bytes per frame");
        Assert.Equal(0, least);
    }

    [Fact]
    public void FadeShrinksInstancesOnTheCpuPathAsTheShaderDoes()
    {
        var instances = new NodeInstances(1) { DrawDistance = 60, FadeDistance = 15 };
        Assert.Equal(1, instances.Fade(10));
        Assert.Equal(1, instances.Fade(45));
        Assert.Equal(.5f, instances.Fade(52.5f), 5);
        Assert.Equal(0, instances.Fade(60));
        Assert.Equal(1, new NodeInstances(1) { DrawDistance = 60 }.Fade(59));
        // The CPU path leaves out what lies beyond the draw distance.
        var scene = MeadowDemo.Create(5000, InstanceCulling.Cpu);
        var near = new PacketReader(Builder(scene, gpu: false).Build(new OrbitCamera { Radius = 5, Beta = 1.2f, Far = 400 }, 1.5f, Lighting)).Header(7);
        var far = new PacketReader(Builder(scene, gpu: false).Build(new OrbitCamera { Radius = 150, Beta = 1.2f, Far = 400 }, 1.5f, Lighting)).Header(7);
        Assert.Equal(12, far);                               // from 150 m only the 6 trees (trunk and crown) are left
        Assert.True(near > 100);
    }
}

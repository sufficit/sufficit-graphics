using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

// C20: shadow arrays are allocated on first use and released when shadows are off or have been idle for a while. The header
// carries the decision (layer capacities 25, 26, 29 and the tint size 34; 0 releases) and the estimate follows it.
public class ShadowResidencyTests
{
    private static readonly OrbitCamera Camera = new() { Radius = 14, Beta = 1.1f };

    private static PacketReader Frame(FrameBuilder frame, SceneLighting lighting) => new(frame.Build(Camera, 1, lighting));

    private static long ShadowBytes(FrameBuilder frame) => GpuMemoryEstimator.ShadowMaps(frame, 2048);

    [Fact]
    public void NothingIsAllocatedWhileShadowsAreOff()
    {
        var scene = TestScenes.Box();
        var frame = new FrameBuilder(scene, new GpuResources(scene));
        Assert.Equal(0, ShadowBytes(frame));
        var p = Frame(frame, new SceneLighting { Shadows = false });
        Assert.Equal(0, p.Header(26));
        Assert.Equal(0, p.Header(25));
        Assert.Equal(0, p.Header(29));
        Assert.Equal(0, p.Header(34));
        Assert.Equal(0, ShadowBytes(frame));
        // The default sun only needs the cascades: the spot and point arrays stay unallocated.
        p = Frame(frame, new SceneLighting());
        Assert.Equal(FrameBuilder.MaxCascades, p.Header(26));
        Assert.Equal(0, p.Header(25));
        Assert.Equal(0, p.Header(29));
        Assert.Equal(2048L * 2048 * FrameBuilder.MaxCascades * 2, ShadowBytes(frame));
    }

    [Fact]
    public void TurningShadowsOffReleasesEveryArrayOnTheNextFrame()
    {
        var scene = WebGpuSpotShadowTests.Lamps((new(-4, 5, 0), 100), (new(4, 5, 0), 100));
        scene.Add(new Node("bulb") { Translation = new(0, 3, 3), Light = new Light { Kind = LightKind.Point, Intensity = 100, Range = 10 } });
        var frame = new FrameBuilder(scene, new GpuResources(scene));
        var lighting = new SceneLighting();
        var p = Frame(frame, lighting);
        Assert.Equal(0, p.Header(26));                    // no directional light
        Assert.Equal(4, p.Header(29));                    // the spot budget
        Assert.Equal(12, p.Header(25));                   // six faces per budgeted point light
        Assert.Equal(1024L * 1024 * 4 * 4 + 512L * 512 * 12 * 4, ShadowBytes(frame));
        lighting.Shadows = false;
        p = Frame(frame, lighting);
        Assert.Equal(0, p.Header(29));
        Assert.Equal(0, p.Header(25));
        Assert.Equal(0, ShadowBytes(frame));
        lighting.Shadows = true;
        lighting.SpotShadows = 0;
        p = Frame(frame, lighting);
        Assert.Equal(0, p.Header(29));                    // a zero budget releases at once too
        Assert.Equal(12, p.Header(25));
    }

    [Fact]
    public void AnArrayIdleForAWhileIsReleasedAndComesBackWhenNeeded()
    {
        var scene = WebGpuSpotShadowTests.Lamps((new(-4, 5, 0), 100));
        var lamp = scene.Nodes.Single(n => n.Light is not null).Light!;
        var frame = new FrameBuilder(scene, new GpuResources(scene));
        var lighting = new SceneLighting();
        Assert.Equal(4, Frame(frame, lighting).Header(29));
        // The light goes dark (or leaves the view): its array survives short gaps.
        lamp.Intensity = 0;
        for (var i = 0; i < FrameBuilder.ShadowReleaseFrames; i++) Assert.Equal(4, Frame(frame, lighting).Header(29));
        Assert.Equal(0, Frame(frame, lighting).Header(29));
        Assert.Equal(0, ShadowBytes(frame));
        lamp.Intensity = 100;
        Assert.Equal(4, Frame(frame, lighting).Header(29));
    }

    [Fact]
    public void TintLayersFollowTheTransmissiveCasters()
    {
        var scene = new Scene();
        scene.Add(new Node("ground") { Mesh = MeshBuilder.ToMesh("g", MeshBuilder.Plane(20, 20)) });
        var glass = new Material { Name = "glass", TransmissionFactor = 1 };
        scene.Add(new Node("glass") { Translation = new(0, 1, 0), Mesh = MeshBuilder.ToMesh("glass", MeshBuilder.Sphere(.5f, 16, 8, glass)) });
        var frame = new FrameBuilder(scene, new GpuResources(scene));
        var lighting = new SceneLighting();
        var p = Frame(frame, lighting);
        Assert.True(p.Header(33) > 0);
        Assert.Equal(512, p.Header(34));
        var (layers, size) = frame.TintTargets;
        Assert.Equal((p.Header(33), 512), (layers, size));
        Assert.True(ShadowBytes(frame) > 2048L * 2048 * FrameBuilder.MaxCascades * 2);
        // Hidden glass leaves the layers allocated for a while; turning the feature off releases them at once.
        scene.Nodes[1].Visible = false;
        p = Frame(frame, lighting);
        Assert.Equal(0, p.Header(33));
        Assert.Equal(512, p.Header(34));
        lighting.TransmissiveShadows = false;
        p = Frame(frame, lighting);
        Assert.Equal(0, p.Header(34));
        Assert.Equal(2048L * 2048 * FrameBuilder.MaxCascades * 2, ShadowBytes(frame));
    }
}

using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

// C25: a shadow map layer is drawn again only when its light projection or one of its casters changed; a static scene draws
// its shadow maps once.
public class ShadowCacheTests
{
    private static readonly OrbitCamera Camera = new() { Radius = 14, Beta = 1.1f };
    private static readonly OrbitCamera Wide = new() { Radius = 24, Beta = 1.1f };

    // The shadow layers the pass graph draws this frame, as (depth target, layer): 3 cascade, 4 spot, 5 point-light face.
    internal static (uint Target, uint Layer)[] DrawnLayers(PacketReader p) =>
        p.Passes.Where(e => e[0] == PassGraph.DrawPass && e[5] is PassGraph.CascadeLayer or PassGraph.SpotLayer or PassGraph.PointLayer)
            .Select(e => (e[5], e[6])).ToArray();

    private static PacketReader Frame(FrameBuilder frame, SceneLighting lighting, bool full = false, OrbitCamera? camera = null) =>
        new(frame.Build(camera ?? Camera, 1, lighting, full));

    [Fact]
    public void AStaticSceneDrawsItsShadowMapsOnce()
    {
        var scene = TestScenes.Everything();
        var frame = new FrameBuilder(scene, new GpuResources(scene, scene.Water));
        var lighting = new SceneLighting();
        var first = Frame(frame, lighting);
        var total = first.ShadowPasses;
        Assert.Equal(3 + 1 + 6, total);                        // cascades, the spot light, the lantern's six faces
        Assert.Equal(total, DrawnLayers(first).Length);
        Assert.Equal(new ShadowPassCounts(total, 0), frame.ShadowPasses);
        for (var i = 0; i < 3; i++)
        {
            var p = Frame(frame, lighting);
            Assert.Equal(total, p.ShadowPasses);               // every pass keeps its matrix (the globals and tint passes use them)
            Assert.Empty(DrawnLayers(p));
            Assert.Equal(0, p.Header(5));                      // no shadow draws are sent
            Assert.All(Enumerable.Range(0, total), pass => Assert.Equal(0u, p.U(p.ShadowCountsOffset + pass)));
            Assert.Equal(new ShadowPassCounts(0, total), frame.ShadowPasses);
            Assert.True(p.Header(33) > 0);                     // the transmissive tint layers still run
            Assert.Equal(1f, p.Words[FrameBuilder.HeaderWords + GlobalsLayout.ShadowParams + 3]); // the cascade lookup stays on
        }
    }

    [Fact]
    public void MovingACasterRedrawsOnlyTheMapsThatSeeIt()
    {
        var scene = WebGpuSpotShadowTests.Lamps((new(-8, 5, 0), 100), (new(8, 5, 0), 100), (new(0, 5, -8), 100));
        var frame = new FrameBuilder(scene, new GpuResources(scene));
        var lighting = new SceneLighting();
        var first = Frame(frame, lighting, camera: Wide);
        Assert.Equal(3, DrawnLayers(first).Length);
        // Layer of each lamp's light, from its local light entry (slot + 1).
        var layer = Enumerable.Range(0, 3).ToDictionary(i => i, i => (uint)first.Words[first.LocalLight(i) + 14] - 1);
        Frame(frame, lighting, camera: Wide);
        var crate = scene.Nodes.Where(n => n.Name == "crate").ToArray();
        crate[1].Translation += new Vector3(.3f, 0, 0);       // under the second lamp
        Assert.Equal([(PassGraph.SpotLayer, layer[1])], DrawnLayers(Frame(frame, lighting, camera: Wide)));
        Assert.Empty(DrawnLayers(Frame(frame, lighting, camera: Wide)));
        // A caster outside every cone changes no map; one that enters a cone does.
        var far = scene.Add(new Node("far") { Translation = new(30, .5f, 30), Mesh = MeshBuilder.ToMesh("f", MeshBuilder.Box(Vector3.One)) });
        Assert.Equal(3, DrawnLayers(Frame(frame, lighting, camera: Wide)).Length); // a structure change: every map is drawn again
        far.Translation = new(31, .5f, 30);
        Assert.Empty(DrawnLayers(Frame(frame, lighting, camera: Wide)));
        far.Translation = new(0, .5f, -8);
        Assert.Equal([(PassGraph.SpotLayer, layer[2])], DrawnLayers(Frame(frame, lighting, camera: Wide)));
        far.Visible = false;
        Assert.Equal([(PassGraph.SpotLayer, layer[2])], DrawnLayers(Frame(frame, lighting, camera: Wide)));
    }

    [Fact]
    public void MovingALightRedrawsOnlyItsMaps()
    {
        var scene = TestScenes.Everything();
        var frame = new FrameBuilder(scene, new GpuResources(scene, scene.Water));
        var lighting = new SceneLighting();
        Frame(frame, lighting);
        Frame(frame, lighting);
        scene.Nodes.First(n => n.Name == "lamp").Translation += new Vector3(.2f, 0, 0);
        Assert.Equal([(PassGraph.SpotLayer, 0u)], DrawnLayers(Frame(frame, lighting)));
        scene.Nodes.First(n => n.Name == "globe").Translation += new Vector3(0, .1f, 0);
        var drawn = DrawnLayers(Frame(frame, lighting));
        // The lantern moved with its globe: its six faces, and the cascades and the spot map where the globe casts.
        Assert.Equal(6, drawn.Count(d => d.Target == PassGraph.PointLayer));
        Assert.Empty(DrawnLayers(Frame(frame, lighting)));
        // Moving the camera refits the cascades only.
        var moved = new OrbitCamera { Radius = 14, Beta = 1.1f, Alpha = .3f };
        Assert.All(DrawnLayers(Frame(frame, lighting, camera: moved)), d => Assert.Equal(PassGraph.CascadeLayer, d.Target));
    }

    [Fact]
    public void LostStateMaterialEditsAndNewArraysRedrawEverything()
    {
        var scene = WebGpuSpotShadowTests.Lamps((new(-4, 5, 0), 100), (new(4, 5, 0), 100));
        var frame = new FrameBuilder(scene, new GpuResources(scene));
        var lighting = new SceneLighting();
        Frame(frame, lighting);
        Assert.Empty(DrawnLayers(Frame(frame, lighting)));
        Assert.Equal(2, DrawnLayers(Frame(frame, lighting, full: true)).Length); // the executor lost its state
        Assert.Empty(DrawnLayers(Frame(frame, lighting)));
        scene.Nodes.First(n => n.Name == "crate").Mesh!.Primitives[0].Material = new Material { Name = "other" };
        Assert.Equal(2, DrawnLayers(Frame(frame, lighting)).Length); // material reassigned
        Assert.Empty(DrawnLayers(Frame(frame, lighting)));
        lighting.SpotShadowMapSize = 512;                       // the spot array is allocated again
        Assert.Equal(2, DrawnLayers(Frame(frame, lighting)).Length);
        lighting.ShadowMapCaching = false;
        Assert.Equal(2, DrawnLayers(Frame(frame, lighting)).Length);
        Assert.Equal(2, DrawnLayers(Frame(frame, lighting)).Length);
        lighting.ShadowMapCaching = true;
        Assert.Equal(2, DrawnLayers(Frame(frame, lighting)).Length); // nothing was remembered while off
        Assert.Empty(DrawnLayers(Frame(frame, lighting)));
    }

    [Fact]
    public void SwayingCastersRedrawWhileTheWindBlows()
    {
        var scene = WebGpuSpotShadowTests.Lamps((new(0, 5, 0), 100));
        scene.Nodes.First(n => n.Name == "crate").Mesh!.Primitives[0].Material = new Material { Name = "leaves", WindResponse = 1 };
        var frame = new FrameBuilder(scene, new GpuResources(scene));
        var lighting = new SceneLighting();
        Frame(frame, lighting);
        Assert.Empty(DrawnLayers(Frame(frame, lighting)));     // no wind: the plant stands still
        scene.Weather.Wind.Speed = 5;
        Assert.Single(DrawnLayers(Frame(frame, lighting)));
        Assert.Single(DrawnLayers(Frame(frame, lighting)));
        scene.Weather.Wind.Speed = 0;
        Assert.Single(DrawnLayers(Frame(frame, lighting)));    // back to rest: drawn once more
        Assert.Empty(DrawnLayers(Frame(frame, lighting)));
    }

    [Fact]
    public void ALightChosenAgainKeepsItsLayerWhenTheCameraReordersTheBudget()
    {
        var scene = WebGpuSpotShadowTests.Lamps((new(-4, 5, 0), 100), (new(4, 5, 0), 100));
        var frame = new FrameBuilder(scene, new GpuResources(scene));
        var lighting = new SceneLighting();
        var left = new OrbitCamera { Target = new(-4, 0, 0), Radius = 12, Beta = 1.1f };
        var right = new OrbitCamera { Target = new(4, 0, 0), Radius = 12, Beta = 1.1f };
        var a = Frame(frame, lighting, camera: left);
        Assert.Equal(1f, a.Words[a.LocalLight(0) + 14]);       // the nearer lamp scores higher: first slot
        var b = Frame(frame, lighting, camera: right);
        // Now the other lamp scores higher, but each light keeps its layer: the light section (slots included) is not even
        // resent, and neither map is drawn again.
        Assert.Equal(0, b.Header(30));
        Assert.Empty(DrawnLayers(b));
        // A new frame (no history) takes score order.
        var fresh = Frame(new FrameBuilder(scene, new GpuResources(scene)), lighting, camera: right);
        Assert.Equal(2f, fresh.Words[fresh.LocalLight(0) + 14]);
    }

    // Spot lamps with crates, a lantern with cube shadows and a sun with cascades.
    private static Scene Plaza()
    {
        var scene = WebGpuSpotShadowTests.Lamps((new(-8, 5, 0), 100), (new(8, 5, 0), 100), (new(0, 5, -8), 100));
        var globe = scene.Add(new Node("globe") { Translation = new(0, 1.5f, 3), Mesh = MeshBuilder.ToMesh("globe", MeshBuilder.Sphere(.15f, 12, 6)) });
        globe.AddChild(new Node("flame") { Light = new Light { Kind = LightKind.Point, Intensity = 20, Range = 8 } });
        scene.Add(new Node("sun") { Rotation = Quaternion.CreateFromYawPitchRoll(.6f, -.9f, 0), Light = new Light { Kind = LightKind.Directional, Intensity = 3 } });
        return scene;
    }

    [Fact]
    public void CachedAndRedrawnFramesAllocateNothing()
    {
        var scene = Plaza();
        var lighting = new SceneLighting { Environment = null };
        Assert.Equal(0, FrameAllocationTests.BytesPerFrame(scene, Camera, lighting));
        // A caster that moves every frame: some layers are drawn, the others reused.
        var frame = new FrameBuilder(scene, new GpuResources(scene));
        var crate = scene.Nodes.First(n => n.Name == "crate");
        var least = long.MaxValue;
        for (var round = 0; round < 4; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 20; i++)
            {
                crate.Translation = new Vector3(-8 + (i % 2) * .1f, .5f, 0);
                frame.BuildPacket(Camera, 1.5f, lighting);
            }
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, least);
        Assert.True(frame.ShadowPasses is { Rendered: > 0, Cached: > 0 }, $"{frame.ShadowPasses}");
    }
}

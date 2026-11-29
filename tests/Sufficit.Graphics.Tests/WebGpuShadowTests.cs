using System.Numerics;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

// C15g: reverse-Z depth, cascade blending and point-light cube shadows.
public class WebGpuShadowTests
{
    private const int G = FrameBuilder.HeaderWords;

    private static float Depth(Matrix4x4 viewProj, Vector3 p)
    {
        var clip = Vector4.Transform(new Vector4(p, 1), viewProj);
        return clip.Z / clip.W;
    }

    [Fact]
    public void ReversedProjectionMapsNearToOneAndFarToZero()
    {
        var camera = new OrbitCamera { Target = Vector3.Zero, Radius = 10, Alpha = MathF.PI / 2, Beta = MathF.PI / 2, Near = .1f, Far = 5000 };
        var viewProj = camera.View * camera.ReversedProjection(1.5f);
        var eye = camera.Position;
        var forward = Vector3.Normalize(camera.Target - eye);
        Assert.Equal(1, Depth(viewProj, eye + forward * .1f), 4);
        Assert.Equal(0, Depth(viewProj, eye + forward * 5000), 4);
        // Nearer is greater, so the executor tests "greater" and clears to 0.
        Assert.True(Depth(viewProj, eye + forward * 2) > Depth(viewProj, eye + forward * 3));
        Assert.Equal("greater", FrameBuilder.DepthCompare);
        Assert.Equal(0, FrameBuilder.DepthClear);
        // Kilometre scale: two points 10 cm apart at 3 km still get distinct float depths.
        Assert.NotEqual(Depth(viewProj, eye + forward * 3000), Depth(viewProj, eye + forward * 3000.1f));
        // Same clip volume as the conventional projection: the frustum planes still hold.
        Assert.InRange(Depth(viewProj, camera.Target), 0, 1);
    }

    [Fact]
    public void FramesUseTheReversedProjection()
    {
        var scene = new Scene();
        scene.Add(new Node("box") { Mesh = MeshBuilder.ToMesh("b", MeshBuilder.Box(Vector3.One)) });
        var camera = new OrbitCamera();
        var p = new PacketReader(new FrameBuilder(scene, new GpuResources(scene)).Build(camera, 1, new SceneLighting()));
        var w = p.Words;
        var viewProj = new Matrix4x4(w[G], w[G + 1], w[G + 2], w[G + 3], w[G + 4], w[G + 5], w[G + 6], w[G + 7],
            w[G + 8], w[G + 9], w[G + 10], w[G + 11], w[G + 12], w[G + 13], w[G + 14], w[G + 15]);
        var expected = camera.View * camera.ReversedProjection(1);
        Assert.Equal(expected.M33, viewProj.M33, 5);
        Assert.Equal(expected.M43, viewProj.M43, 5);
        Assert.True(Depth(viewProj, camera.Target) > Depth(viewProj, camera.Target - Vector3.UnitZ * 2));
    }

    [Fact]
    public void CascadesCarryABlendBandBeforeEachSplit()
    {
        var scene = new Scene();
        scene.Add(new Node("ground") { Mesh = MeshBuilder.ToMesh("g", MeshBuilder.Plane(200, 200)) });
        scene.Add(new Node("post") { Translation = new(0, 1, 0), Mesh = MeshBuilder.ToMesh("p", MeshBuilder.Box(new(1, 2, 1))) });
        var camera = new OrbitCamera { Radius = 10, Beta = 1.3f, Near = .1f, Far = 1000 };
        float[] Info(float blend) => new PacketReader(new FrameBuilder(scene, new GpuResources(scene))
            .Build(camera, 1.5f, new SceneLighting { ShadowCascades = 3, ShadowDistance = 60, ShadowCascadeBlend = blend })).Words;
        var w = Info(.2f);
        var previous = .1f;
        for (var i = 0; i < 3; i++)
        {
            var split = w[G + 328 + i * 4];
            Assert.Equal(.2f * (split - previous), w[G + 328 + i * 4 + 2], 3);
            previous = split;
        }
        Assert.All(Enumerable.Range(0, 3), i => Assert.Equal(0, Info(0)[G + 328 + i * 4 + 2]));
    }

    private static Scene Lanterns(params Vector3[] positions)
    {
        var scene = new Scene();
        scene.Add(new Node("ground") { Mesh = MeshBuilder.ToMesh("g", MeshBuilder.Plane(40, 40)) });
        scene.Add(new Node("crate") { Translation = new(1.5f, .5f, 0), Mesh = MeshBuilder.ToMesh("c", MeshBuilder.Box(Vector3.One)) });
        foreach (var position in positions)
        {
            // A glass globe around the flame: the light's fixture, which must not shadow its own light.
            var globe = scene.Add(new Node("globe") { Translation = position, Mesh = MeshBuilder.ToMesh("s", MeshBuilder.Sphere(.15f, 12, 6)) });
            globe.AddChild(new Node("flame") { Light = new Light { Kind = LightKind.Point, Intensity = 20, Range = 8 } });
        }
        return scene;
    }

    [Fact]
    public void PointLightsGetSixFacePassesWithMatricesFromCSharp()
    {
        var scene = Lanterns(new Vector3(0, 1, 0));
        var camera = new OrbitCamera { Radius = 8, Beta = 1.2f };
        var p = new PacketReader(new FrameBuilder(scene, new GpuResources(scene)).Build(camera, 1, new SceneLighting()));
        Assert.Equal(6, p.Header(23));
        Assert.Equal(512, p.Header(24));
        Assert.Equal(12, p.Header(25));                 // two budgeted lights by default
        Assert.Equal(1, p.Words[G + 352]);              // one shadowed point light
        Assert.Equal(1, p.Words[p.LocalLight(0) + 13]); // the light points at cube slot 0
        // The crate at +X of the light lands inside the +X face (pass after the cascade and spot passes) and in front of it.
        var cascades = p.Header(21) + p.Header(27);
        var face = p.ShadowPassMatrix(cascades);
        var clip = Vector4.Transform(new Vector4(1.5f, .5f, 0, 1), face);
        Assert.True(clip.W > 0);
        Assert.InRange(clip.X / clip.W, -1, 1);
        Assert.InRange(clip.Y / clip.W, -1, 1);
        Assert.InRange(clip.Z / clip.W, 0, 1);
        // The face matrices in the globals match the passes.
        Assert.Equal(face.M11, p.Words[G + 356], 5);
        // The globe encloses the flame and is skipped: only the ground and the crate cast into the +X face.
        var counts = Enumerable.Range(0, p.ShadowPasses).Select(i => (int)p.U(p.ShadowCountsOffset + i)).ToArray();
        var first = p.ShadowCountsOffset + p.ShadowPasses + counts.Take(cascades).Sum() * FrameBuilder.ShadowDrawWords;
        var resources = new GpuResources(scene);
        var globe = resources.MeshId(scene.Nodes[2].Mesh!.Primitives[0]);
        var meshes = Enumerable.Range(0, counts.Skip(cascades).Sum()).Select(d => (int)p.U(first + d * FrameBuilder.ShadowDrawWords + 1)).ToArray();
        Assert.NotEmpty(meshes);
        Assert.DoesNotContain(globe, meshes);
    }

    [Fact]
    public void PointShadowsAreBudgetedToTheStrongestLightsOnScreen()
    {
        var scene = Lanterns(new Vector3(0, 1, 0), new Vector3(-3, 1, 0), new Vector3(3, 1, -2), new Vector3(0, 1, 400));
        var camera = new OrbitCamera { Radius = 8, Beta = 1.2f, Far = 1000 };
        var p = new PacketReader(new FrameBuilder(scene, new GpuResources(scene)).Build(camera, 1, new SceneLighting { PointShadows = 2 }));
        Assert.Equal(12, p.Header(23));
        var slots = Enumerable.Range(0, 4).Select(i => p.Words[p.LocalLight(i) + 13]).ToArray();
        Assert.Equal(2, slots.Count(s => s > 0));
        Assert.Equal(0, slots[3]);                       // behind the camera, 400 m away: no cube shadow
        Assert.Equal(0, new PacketReader(new FrameBuilder(scene, new GpuResources(scene))
            .Build(camera, 1, new SceneLighting { PointShadows = 0 })).Header(23));
    }
}

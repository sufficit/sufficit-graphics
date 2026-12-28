using System.Numerics;
using Sufficit.Graphics.Animation;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.Viewer;
using Sufficit.Graphics.WebGpu;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// C32: <see cref="Node.ShadowMesh"/>, a simpler mesh that casts a node's shadows. Only the shadow draws change: they
/// name the proxy's mesh, primitive by primitive, while the main draws, the object slots and the materials stay.
/// </summary>
public class ShadowMeshTests(ITestOutputHelper output)
{
    private static readonly OrbitCamera Camera = new() { Target = new(0, 1, 0), Radius = 12, Beta = 1.1f, Far = 200 };
    private static readonly SceneLighting Lighting = new() { Environment = null };

    // Mesh ids of the shadow draws of a packet (word 1 of each).
    private static uint[] ShadowMeshes(PacketReader p)
    {
        var first = p.ShadowCountsOffset + p.ShadowPasses;
        return Enumerable.Range(0, p.Header(5)).Select(d => p.U(first + d * FrameBuilder.ShadowDrawWords + 1)).ToArray();
    }

    private static (Scene Scene, Node Node) Statue(Mesh? proxy)
    {
        var scene = new Scene();
        var mesh = new Mesh { Name = "statue" };
        mesh.Primitives.Add(MeshBuilder.Sphere(1, 32, 16, new Material { Name = "stone" }));
        mesh.Primitives.Add(MeshBuilder.Box(new Vector3(2, .4f, 2), new Material { Name = "plinth" }));
        var node = scene.Add(new Node("statue") { Translation = new(0, 1, 0), Mesh = mesh, ShadowMesh = proxy });
        return (scene, node);
    }

    [Fact]
    public void TheShadowDrawsUseTheProxyAndTheMainDrawsDoNot()
    {
        var proxy = MeshBuilder.ToMesh("proxy", MeshBuilder.Sphere(1, 8, 4));
        var (plainScene, _) = Statue(null);
        var (scene, node) = Statue(proxy);
        var (plainResources, resources) = (new GpuResources(plainScene), new GpuResources(scene));
        var plain = new PacketReader(new FrameBuilder(plainScene, plainResources).Build(Camera, 1.5f, Lighting));
        var p = new PacketReader(new FrameBuilder(scene, resources).Build(Camera, 1.5f, Lighting));
        // Three meshes instead of two; the main draws are those of the scene without a proxy.
        Assert.Equal(2, plainResources.Meshes.Count);
        Assert.Equal(3, resources.Meshes.Count);
        Assert.Equal(plain.Draws(1), p.Draws(1));
        var proxyId = (uint)resources.MeshId(proxy.Primitives[0]);
        // The proxy has one primitive: it stands for the sphere, and the plinth, which it does not have, casts nothing.
        Assert.All(ShadowMeshes(plain), id => Assert.InRange(id, 0u, 1u));
        Assert.Equal(2, ShadowMeshes(plain).Distinct().Count());
        Assert.All(ShadowMeshes(p), id => Assert.Equal(proxyId, id));
        Assert.Equal(ShadowMeshes(plain).Length / 2, ShadowMeshes(p).Length);
    }

    [Fact]
    public void AssigningAndRemovingAProxyRebuildsTheShadowDrawsAndReleasesItsMesh()
    {
        var (scene, node) = Statue(null);
        var resources = new GpuResources(scene);
        var frame = new FrameBuilder(scene, resources);
        var before = ShadowMeshes(new PacketReader(frame.Build(Camera, 1.5f, Lighting)));
        var proxy = MeshBuilder.ToMesh("proxy", MeshBuilder.Sphere(1, 8, 4));
        node.ShadowMesh = proxy;
        var with = ShadowMeshes(new PacketReader(frame.Build(Camera, 1.5f, Lighting)));
        var proxyId = resources.MeshId(proxy.Primitives[0]);
        Assert.All(with, id => Assert.Equal((uint)proxyId, id));
        Assert.NotEmpty(with);                                // a structure change: the cascades are drawn again
        node.ShadowMesh = null;
        Assert.Equal(before, ShadowMeshes(new PacketReader(frame.Build(Camera, 1.5f, Lighting))));
        Assert.True(resources.IsMeshReleased(proxyId));
    }

    [Fact]
    public void MorphedAndMaskedPrimitivesKeepTheirOwnGeometry()
    {
        var scene = new Scene();
        var masked = MeshBuilder.Box(Vector3.One, new Material { AlphaMode = AlphaMode.Mask });
        var morphed = MeshBuilder.Box(Vector3.One);
        morphed.Targets.Add(new MorphTarget { Positions = new Vector3[morphed.VertexCount] });
        var mesh = new Mesh { Name = "two" };
        mesh.Primitives.Add(masked);
        mesh.Primitives.Add(morphed);
        var proxy = new Mesh { Name = "proxy" };
        proxy.Primitives.Add(MeshBuilder.Box(Vector3.One));
        proxy.Primitives.Add(MeshBuilder.Box(Vector3.One));
        var node = scene.Add(new Node("n") { Translation = new(0, 1, 0), Mesh = mesh, ShadowMesh = proxy });
        var resources = new GpuResources(scene);
        Assert.Equal(resources.MeshId(masked), resources.ShadowMeshId(node, masked, 0));
        Assert.Equal(resources.MeshId(morphed), resources.ShadowMeshId(node, morphed, 1));
    }

    [Fact]
    public void AnEmptyProxyCastsNothingEvenForMaskedAndMorphedPrimitives()
    {
        var scene = new Scene();
        var masked = MeshBuilder.Box(Vector3.One, new Material { AlphaMode = AlphaMode.Mask });
        var morphed = MeshBuilder.Box(Vector3.One);
        morphed.Targets.Add(new MorphTarget { Positions = new Vector3[morphed.VertexCount] });
        var mesh = new Mesh { Name = "two" };
        mesh.Primitives.Add(masked);
        mesh.Primitives.Add(morphed);
        var node = scene.Add(new Node("n") { Translation = new(0, 1, 0), Mesh = mesh });
        var frame = new FrameBuilder(scene, new GpuResources(scene));
        var casting = new PacketReader(frame.Build(Camera, 1.5f, Lighting));
        Assert.NotEmpty(ShadowMeshes(casting));
        var mainDraws = casting.Header(1);
        node.ShadowMesh = new Mesh { Name = "none" };
        var silent = new PacketReader(frame.Build(Camera, 1.5f, Lighting));
        Assert.Empty(ShadowMeshes(silent));
        Assert.Equal(mainDraws, silent.Header(1));
    }

    [Fact]
    public void ACrowdCastsWithItsShadowMeshAtEveryLevel()
    {
        var (_, body, walk, wave) = Mannequin.Create();
        var crowd = new SkinnedCrowd(body, 40, [walk, wave]);
        crowd.ShadowMesh = Mannequin.Mesh(false);
        var far = crowd.AddLevel(Mannequin.Mesh(false), 14);
        Assert.Same(crowd.ShadowMesh, far.Node.ShadowMesh);    // a level added later takes it too
        for (var c = 0; c < 40; c++) crowd.Place(c, new Vector3(c % 8 * 2 - 7, 0, c / 8 * 3 - 6), Quaternion.Identity);
        var scene = new Scene();
        scene.Add(crowd.Root);
        crowd.Update(.1f, Camera.Position, Camera.View * Camera.Projection(1.5f));
        var resources = new GpuResources(scene);
        var frame = new FrameBuilder(scene, resources);
        var p = new PacketReader(frame.Build(Camera, 1.5f, Lighting));
        var (high, low) = (Mannequin.Mesh().Primitives[0], Mannequin.Mesh(false).Primitives[0]);
        output.WriteLine($"mannequin {high.VertexCount} vertices, shadow mesh {low.VertexCount}");
        Assert.True(low.VertexCount * 3 < high.VertexCount);
        // Both levels are in view (two main draws); every shadow draw names the simple mesh, once per pass.
        Assert.Equal(2, p.Draws(1).Distinct().Count());
        Assert.All(ShadowMeshes(p), id => Assert.Equal((uint)resources.MeshId(low), id));
        Assert.Equal(p.Header(21), ShadowMeshes(p).Length);
        // Without it each level casts with its own mesh.
        crowd.ShadowMesh = null;
        Assert.Equal(2, ShadowMeshes(new PacketReader(frame.Build(Camera, 1.5f, Lighting))).Distinct().Count());
    }

    [Fact]
    public void ProxiesAllocateNothingPerFrame()
    {
        var demo = new CrowdDemo(100);
        Assert.NotNull(demo.Crowd!.ShadowMesh);
        var camera = new OrbitCamera { Radius = 25, Beta = 1.1f, Far = 300 };
        var builder = new FrameBuilder(demo.Scene, new GpuResources(demo.Scene));
        long Run()
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 16; i++)
            {
                demo.Update(.02, camera.Position, camera.View * camera.Projection(1.5f));
                builder.BuildPacket(camera, 1.5f, Lighting);
            }
            return (GC.GetAllocatedBytesForCurrentThread() - before) / 16;
        }
        Run();
        Assert.Equal(0, Math.Min(Run(), Math.Min(Run(), Run())));
    }
}

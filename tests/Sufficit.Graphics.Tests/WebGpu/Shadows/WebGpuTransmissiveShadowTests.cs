using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

// C15l: transmissive casters leave the depth passes and draw into a colour tint layer of each shadow pass they reach.
public class WebGpuTransmissiveShadowTests
{
    // A glass sphere and an opaque crate over a ground, under the default sun, and optionally a spot light above the glass.
    private static Scene GlassOverGround(bool spot = false)
    {
        var scene = new Scene();
        scene.Add(new Node("ground") { Mesh = MeshBuilder.ToMesh("g", MeshBuilder.Plane(20, 20)) });
        var glass = new Material
        {
            Name = "glass", TransmissionFactor = 1, RoughnessFactor = .05f, ThicknessFactor = .5f,
            AttenuationColor = new(.9f, .4f, .1f), AttenuationDistance = .3f
        };
        scene.Add(new Node("glass") { Translation = new(0, 1, 0), Mesh = MeshBuilder.ToMesh("glass", MeshBuilder.Sphere(.5f, 16, 8, glass)) });
        scene.Add(new Node("crate") { Translation = new(2, .5f, 0), Mesh = MeshBuilder.ToMesh("crate", MeshBuilder.Box(Vector3.One)) });
        if (spot)
            scene.Add(new Node("lamp")
            {
                Translation = new(0, 5, 0), Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2),
                Light = new Light { Kind = LightKind.Spot, Intensity = 100, Range = 12, OuterConeAngle = .6f },
            });
        return scene;
    }

    private static (PacketReader Packet, GpuResources Resources) Build(Scene scene, SceneLighting lighting)
    {
        var resources = new GpuResources(scene);
        var camera = new OrbitCamera { Radius = 8, Beta = 1.1f };
        return (new PacketReader(new FrameBuilder(scene, resources).Build(camera, 1.4f, lighting)), resources);
    }

    [Fact]
    public void GlassDrawsIntoTintLayersInsteadOfTheDepthPasses()
    {
        var scene = GlassOverGround();
        var (p, resources) = Build(scene, new SceneLighting());
        var glass = resources.MaterialId(scene.Nodes[1].Mesh!.Primitives[0].Material);
        var cascades = p.Header(21);
        Assert.True(cascades > 0);
        Assert.InRange(p.Header(33), 1, cascades);        // a tint layer for each cascade the glass reaches
        Assert.Equal(512, p.Header(34));
        Assert.Equal(p.Header(33), p.Header(35));         // one glass draw per tinted pass
        Assert.Equal(FrameBuilder.TintPassWords, p.Header(36));
        Assert.Equal(FrameBuilder.TintTableWords, p.Header(37));
        Assert.Equal(p.Words.Length, p.Length);
        Assert.All(p.TintDraws(2), material => Assert.Equal((uint)glass, material));
        // The depth passes only draw the crate (the ground does not cast).
        var meshes = resources.MeshId(scene.Nodes[1].Mesh!.Primitives[0]);
        var counts = Enumerable.Range(0, p.ShadowPasses).Select(i => (int)p.U(p.ShadowCountsOffset + i)).Sum();
        var start = p.ShadowCountsOffset + p.ShadowPasses;
        for (var d = 0; d < counts; d++) Assert.NotEqual((uint)meshes, p.U(start + d * FrameBuilder.ShadowDrawWords + 1));
        // Cascade c uses table slot c; tinted passes get consecutive layers.
        var table = p.TintTable;
        var layer = 0u;
        for (var c = 0; c < cascades; c++)
        {
            var entry = p.TintPass(c);
            Assert.Equal(0u, entry[2]);                   // compared against the cascade map
            Assert.Equal((uint)c, entry[3]);
            if (entry[0] == 0) { Assert.Equal(0u, table[c]); continue; }
            Assert.Equal(layer, entry[1]);
            Assert.Equal(layer + 1, table[c]);
            layer++;
        }
        Assert.Equal(512u, table[FrameBuilder.TintSizeWord]);
    }

    [Fact]
    public void SpotPassesUseTheirOwnTintSlots()
    {
        var (p, _) = Build(GlassOverGround(spot: true), new SceneLighting());
        Assert.Equal(0, p.Header(21));                    // a scene with lights gets no default sun
        Assert.Equal(1, p.Header(27));
        Assert.Equal(1, p.Header(33));
        Assert.Equal([1u, 0u, 1u, 0u], p.TintPass(0));    // one draw into layer 0, compared against spot layer 0
        Assert.Equal(1u, p.TintTable[FrameBuilder.TintSpotSlot]);
        Assert.Equal(0u, p.TintTable[0]);
    }

    [Fact]
    public void WithoutTransmissiveShadowsTheGlassCastsNothing()
    {
        var scene = GlassOverGround();
        var (p, resources) = Build(scene, new SceneLighting { TransmissiveShadows = false, TransmissiveShadowMapSize = 100 });
        Assert.Equal(0, p.Header(33));
        Assert.Equal(0, p.Header(35));
        Assert.Equal(0, p.Header(34));                    // turned off: the executor holds no tint layers
        Assert.Equal(128, Build(scene, new SceneLighting { TransmissiveShadowMapSize = 100 }).Packet.Header(34)); // a multiple of 64
        Assert.Equal(p.Words.Length, p.Length);           // no tint section
        var glass = (uint)resources.MeshId(scene.Nodes[1].Mesh!.Primitives[0]);
        var counts = Enumerable.Range(0, p.ShadowPasses).Select(i => (int)p.U(p.ShadowCountsOffset + i)).Sum();
        var start = p.ShadowCountsOffset + p.ShadowPasses;
        for (var d = 0; d < counts; d++) Assert.NotEqual(glass, p.U(start + d * FrameBuilder.ShadowDrawWords + 1));
    }

    [Fact]
    public void OpaqueScenesSendNoTintSection()
    {
        var scene = GlassOverGround();
        scene.Nodes[1].Visible = false;
        var (p, _) = Build(scene, new SceneLighting());
        Assert.Equal(0, p.Header(33));
        Assert.Equal(p.Words.Length, p.Length);
    }

    [Fact]
    public void TintPassesAllocateNothingPerFrame()
    {
        var scene = GlassOverGround(spot: true);
        scene.Add(new Node("sun") { Rotation = Quaternion.CreateFromYawPitchRoll(.5f, -.85f, 0), Light = new Light { Kind = LightKind.Directional, Intensity = 2 } });
        var camera = new OrbitCamera { Radius = 8, Beta = 1.1f };
        var without = FrameAllocationTests.BytesPerFrame(scene, camera, new SceneLighting { Environment = null, TransmissiveShadows = false });
        var with = FrameAllocationTests.BytesPerFrame(scene, camera, new SceneLighting { Environment = null });
        Assert.Equal(without, with);
    }

    [Fact]
    public void TintSlotsFitTheTable()
    {
        Assert.True(FrameBuilder.TintPointSlot + FrameBuilder.MaxPointShadows * 6 <= FrameBuilder.TintSizeWord);
        Assert.Contains("fn fsShadowTint", WgslShaders.Scene);
        Assert.DoesNotContain("shadowTint", WgslShaders.Output(false));   // the fog pass keeps its own bind group
    }
}

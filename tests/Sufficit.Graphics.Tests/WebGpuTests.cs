using System.Runtime.InteropServices;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

public class WebGpuTests
{
    private static uint U(float[] words, int i) => BitConverter.SingleToUInt32Bits(words[i]);

    private static (Scene Scene, Node Far, Node Near) TwoGlassPanes()
    {
        var scene = new Scene();
        var glass = new Material { AlphaMode = AlphaMode.Blend, BaseColorFactor = new(1, 1, 1, .5f) };
        var solid = new Material();
        scene.Add(new Node("solid") { Mesh = MeshBuilder.ToMesh("s", MeshBuilder.Box(Vector3.One, solid)) });
        var far = scene.Add(new Node("far") { Translation = new(0, 0, -5), Mesh = MeshBuilder.ToMesh("f", MeshBuilder.Plane(1, 1, glass)) });
        var near = scene.Add(new Node("near") { Translation = new(0, 0, 2), Mesh = MeshBuilder.ToMesh("n", MeshBuilder.Plane(1, 1, glass)) });
        return (scene, far, near);
    }

    [Fact]
    public void PacketHasHeaderGlobalsObjectsAndOrderedDraws()
    {
        var (scene, _, _) = TwoGlassPanes();
        var resources = new GpuResources(scene);
        var camera = new OrbitCamera { Target = Vector3.Zero, Radius = 10, Alpha = MathF.PI / 2, Beta = MathF.PI / 2 };
        var p = new PacketReader(new FrameBuilder(scene, resources).Build(camera, 1.5f, new SceneLighting()));

        Assert.Equal(FrameBuilder.HeaderWords, p.Header(0));
        Assert.Equal(FrameBuilder.GlobalWords, p.Header(6));
        Assert.Equal(FrameBuilder.ObjectWords, p.Header(8));
        Assert.Equal(3, p.Header(1));  // draws
        Assert.Equal(3, p.Header(2));  // one slot per (node, primitive), sent on the first frame
        Assert.Equal(3, p.Header(21)); // three shadow cascades
        Assert.Equal(3, p.Header(5));  // shadow casters: only the opaque box, once per cascade
        Assert.Equal(3, p.Header(7));  // instances drawn
        Assert.Equal(6, p.Header(19)); // instance indices: 3 drawn + 3 shadow (one per cascade), no duplicated objects
        Assert.Equal(64, p.Header(18));
        // Camera position sits in the globals after the view-projection matrix.
        Assert.Equal(10, p.Words[FrameBuilder.HeaderWords + 18], 3);
        // Opaque box first (mesh 0), then glass from far (mesh 1, z = -5) to near (mesh 2, z = 2).
        Assert.Equal([0u, 1u, 2u], p.Draws(1));
        Assert.Equal([1u, 1u, 1u], p.Draws(4));
        Assert.Equal(2, resources.Pipelines.Count);
        Assert.Contains(resources.Pipelines, pipeline => pipeline.Blend && pipeline.Cull && pipeline.Topology == "triangle-list");
    }

    [Fact]
    public void BlendedDrawsFlipOrderWhenTheCameraMoves()
    {
        var (scene, _, _) = TwoGlassPanes();
        var resources = new GpuResources(scene);
        var camera = new OrbitCamera { Radius = 20, Alpha = -MathF.PI / 2, Beta = MathF.PI / 2 }; // behind, on -Z
        var p = new PacketReader(new FrameBuilder(scene, resources).Build(camera, 1, new SceneLighting()));
        Assert.Equal([0u, 2u, 1u], p.Draws(1));
    }

    [Fact]
    public void EqualDrawsBecomeOneInstancedDrawAndCulledOnesDisappear()
    {
        var scene = FrameBenchmarkTests.Forest(100);
        var resources = new GpuResources(scene);
        var builder = new FrameBuilder(scene, resources);
        var everything = new OrbitCamera { Target = Vector3.Zero, Radius = 120, Beta = .1f, Far = 1000 };
        var p = new PacketReader(builder.Build(everything, 1, new SceneLighting()));
        Assert.Equal(2, p.Header(1));             // trunks and crowns: two instanced draws
        Assert.Equal([100u, 100u], p.Draws(4));
        Assert.Equal(2, p.Header(5));             // shadow casters batched by mesh

        var close = new OrbitCamera { Target = new(-18, 1, -18), Radius = 6, Beta = 1.2f, Far = 30 };
        p = new PacketReader(builder.Build(close, 1, new SceneLighting()));
        var drawn = p.Draws(4).Sum(c => (long)c);
        Assert.InRange(drawn, 1, 60);              // most of the forest is outside the view
        Assert.Equal(builder.LastInstances, (int)drawn);
        Assert.Equal(0, p.Header(2));             // nothing moved: no object is re-sent
    }

    [Fact]
    public void OnlyChangedSlotsAreResent()
    {
        var scene = FrameBenchmarkTests.Forest(50);
        var builder = new FrameBuilder(scene, new GpuResources(scene));
        var camera = new OrbitCamera { Target = Vector3.Zero, Radius = 60, Beta = .4f, Far = 500 };
        var first = new PacketReader(builder.Build(camera, 1, new SceneLighting()));
        Assert.Equal(100, first.Header(2));
        Assert.Equal(1, first.Header(17));        // one contiguous run

        var quiet = new PacketReader(builder.Build(camera, 1, new SceneLighting()));
        Assert.Equal(0, quiet.Header(2));
        Assert.True(quiet.Words.Length < first.Words.Length / 3);

        scene.Nodes[7].Translation += new Vector3(0, 1, 0);  // tree 7 and its crown move
        var moved = new PacketReader(builder.Build(camera, 1, new SceneLighting()));
        Assert.Equal(2, moved.Header(2));
        Assert.Equal(1, moved.Header(17));        // adjacent slots: one run
        Assert.Equal(scene.Nodes[7].Translation.Y, moved.Entry(14)[13]);

        var full = new PacketReader(builder.Build(camera, 1, new SceneLighting(), full: true));
        Assert.Equal(100, full.Header(2));
    }

    [Fact]
    public void SkinnedObjectsCarryJointMatricesAndHiddenNodesAreSkipped()
    {
        var scene = GltfTests.SampleScene();
        scene.FindNode("camera")!.Visible = false;
        var resources = new GpuResources(scene);
        var p = new PacketReader(new FrameBuilder(scene, resources).Build(new OrbitCamera(), 1, new SceneLighting()));
        // The scene has a spot light, but it points away from the body: no shadow casters.
        Assert.Equal(1, p.Header(1));
        Assert.Equal(2, p.Header(3));
        Assert.Equal(1, p.Header(4));  // one morph weight
        var entry = p.Entry((int)p.DrawSlots()[0]).ToArray();
        uint W(int i) => BitConverter.SingleToUInt32Bits(entry[i]);
        Assert.Equal(0u, W(32));       // joint offset
        Assert.Equal(1u, W(33));       // skinned
        Assert.Equal(0u, W(34));       // first morph row
        Assert.Equal(1u, W(35));       // targets
        Assert.Equal(3u, W(36));       // vertex count
        // Weight comes from the mesh default (0.25) because the node has none.
        Assert.Equal(.25f, p.Words[p.WeightsOffset]);
        // Deltas: target 0 positions then normals, one vec4 row per vertex.
        Assert.Equal(2 * 3 * 4, resources.MorphDeltas.Count);
        Assert.Equal(.1f, resources.MorphDeltas[1 * 4 + 1]);
    }

    [Fact]
    public void ResourcesSeparateSrgbAndLinearUsesOfOneTexture()
    {
        var texture = new Texture { Image = new Image { Data = new byte[] { 1 } } };
        var material = new Material
        {
            BaseColorTexture = new TextureReference { Texture = texture },
            MetallicRoughnessTexture = new TextureReference { Texture = texture },
            EmissiveTexture = new TextureReference { Texture = texture }
        };
        var scene = new Scene();
        scene.Add(new Node { Mesh = MeshBuilder.ToMesh("m", MeshBuilder.Box(Vector3.One, material)) });
        var resources = new GpuResources(scene);
        Assert.Equal(2, resources.Textures.Count);
        Assert.Equal([true, false], resources.Textures.Select(t => t.Srgb));
        Assert.Equal([0, 1, -1, -1, 0, -1, -1, -1, -1, -1], resources.Materials[1].Textures);
        Assert.Equal(MaterialBlock.Floats * 4, resources.Materials[1].Uniform.Length);
    }

    [Fact]
    public void MaterialBlockEncodesTheUvTransformLikeKhrTextureTransform()
    {
        var transform = new TextureTransform(new(.25f, .5f), .3f, new(2, 3));
        var texture = new Texture { Image = new Image { Data = new byte[] { 1 } } };
        var material = new Material
        {
            BaseColorTexture = new TextureReference { Texture = texture, Transform = transform },
            OcclusionTexture = new TextureReference { Texture = texture, TexCoord = 1, Transform = transform with { Rotation = -1 } }
        };
        var block = MemoryMarshal.Cast<byte, float>(MaterialBlock.Build(material)).ToArray();
        var uv = new Vector2(.7f, .2f);
        foreach (var (slot, t) in new[] { (0, transform), (3, transform with { Rotation = -1 }) })
        {
            var expected = t.Apply(uv);
            var row = MaterialBlock.SlotTable + slot * 8;
            Assert.Equal(expected.X, block[row] * uv.X + block[row + 1] * uv.Y + block[row + 2], 4);
            Assert.Equal(expected.Y, block[row + 4] * uv.X + block[row + 5] * uv.Y + block[row + 6], 4);
            Assert.Equal(1, block[row + 7]);                // bound
        }
        Assert.Equal(0, block[MaterialBlock.SlotTable + 3]);         // base colour reads TEXCOORD_0
        Assert.Equal(1, block[MaterialBlock.SlotTable + 3 * 8 + 3]); // occlusion reads TEXCOORD_1
        Assert.Equal(0, block[MaterialBlock.SlotTable + 2 * 8 + 7]); // no normal map
        Assert.Equal(1, block[24]);
    }

    [Fact]
    public void VertexStreamsFillDefaultsAndExpandStrips()
    {
        var strip = new MeshPrimitive { Topology = PrimitiveTopology.TriangleStrip, Positions = [new(0, 0, 0), new(1, 0, 0), new(0, 1, 0), new(1, 1, 0)] };
        var s = VertexStreams.Build(strip);
        Assert.Equal(6, s.IndexCount);
        Assert.Equal(4 * 12, s.Normals.Length);
        Assert.Equal(4 * 16, s.Uvs.Length);          // both UV sets in one vec4
        Assert.Equal(4 * 16, s.Tangents.Length);
        Assert.All(MemoryMarshal.Cast<byte, float>(s.Tangents).ToArray(), value => Assert.Equal(0, value)); // no TANGENT: derivative frame
        Assert.Equal(1f, MemoryMarshal.Cast<byte, float>(s.Colors)[3]);
        Assert.Equal(1f, MemoryMarshal.Cast<byte, float>(s.Weights)[0]);
        Assert.Equal("line-strip", VertexStreams.Topology(PrimitiveTopology.LineStrip));
    }

    [Fact]
    public void VertexStreamsCarryTheSecondUvSetAndTangents()
    {
        var p = new MeshPrimitive { Positions = [new(0, 0, 0), new(1, 0, 0), new(0, 1, 0)], Tangents = [new(1, 0, 0, -1), new(1, 0, 0, -1), new(1, 0, 0, -1)] };
        p.TexCoords.Add([new(0, 0), new(1, 0), new(0, 1)]);
        var s = MemoryMarshal.Cast<byte, float>(VertexStreams.Build(p).Uvs).ToArray();
        Assert.Equal([1, 0, 1, 0], s[4..8]);           // without TEXCOORD_1 the second set repeats the first
        p.TexCoords.Add([new(.5f, .5f), new(.25f, .75f), new(0, 0)]);
        var streams = VertexStreams.Build(p);
        Assert.Equal([1, 0, .25f, .75f], MemoryMarshal.Cast<byte, float>(streams.Uvs).ToArray()[4..8]);
        Assert.Equal([1, 0, 0, -1], MemoryMarshal.Cast<byte, float>(streams.Tangents).ToArray()[..4]);
    }

    [Fact]
    public void OrbitCameraFramesBoundsAndProjectsTheTargetToTheCentre()
    {
        var camera = new OrbitCamera();
        camera.Frame(new BoundingBox(new(-1, 0, -1), new(1, 2, 1)));
        Assert.Equal(new Vector3(0, 1, 0), camera.Target);
        var clip = Vector4.Transform(new Vector4(camera.Target, 1), camera.View * camera.Projection(16f / 9));
        Assert.Equal(0, clip.X / clip.W, 4);
        Assert.Equal(0, clip.Y / clip.W, 4);
        Assert.InRange(clip.Z / clip.W, 0, 1);
        Assert.True(camera.Position.Z > camera.Target.Z);
        var radius = camera.Radius;
        camera.Zoom(100000);
        Assert.Equal(camera.MaxRadius, camera.Radius);
        Assert.True(camera.MaxRadius > radius);
    }
}

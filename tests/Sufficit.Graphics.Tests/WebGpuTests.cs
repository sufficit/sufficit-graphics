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

    private static uint[] DrawField(float[] words, int field)
    {
        var count = (int)U(words, 1);
        var start = FrameBuilder.HeaderWords + (int)U(words, 6) + (int)U(words, 2) * FrameBuilder.ObjectWords + (int)U(words, 3) * 16 + (int)U(words, 4);
        return Enumerable.Range(0, count).Select(d => U(words, start + d * FrameBuilder.DrawWords + field)).ToArray();
    }

    [Fact]
    public void PacketHasHeaderGlobalsObjectsAndOrderedDraws()
    {
        var (scene, _, _) = TwoGlassPanes();
        var resources = new GpuResources(scene);
        var camera = new OrbitCamera { Target = Vector3.Zero, Radius = 10, Alpha = MathF.PI / 2, Beta = MathF.PI / 2 };
        var words = MemoryMarshal.Cast<byte, float>(new FrameBuilder(scene, resources).Build(camera, 1.5f, new SceneLighting())).ToArray();

        Assert.Equal((uint)FrameBuilder.HeaderWords, U(words, 0));
        Assert.Equal((uint)FrameBuilder.ObjectWords, U(words, 8));
        Assert.Equal((uint)FrameBuilder.GlobalWords, U(words, 6));
        Assert.Equal(3u, U(words, 1)); // draws
        Assert.Equal(4u, U(words, 2)); // 3 drawn instances + 1 shadow-caster instance
        Assert.Equal(0u, U(words, 3)); // joints
        Assert.Equal(1u, U(words, 5)); // shadow casters: only the opaque box
        Assert.Equal(3u, U(words, 7)); // instances drawn
        Assert.Equal(FrameBuilder.HeaderWords + FrameBuilder.GlobalWords + 4 * FrameBuilder.ObjectWords + 3 * FrameBuilder.DrawWords
            + FrameBuilder.ShadowDrawWords, words.Length);
        // Camera position sits in the globals after the view-projection matrix.
        Assert.Equal(10, words[FrameBuilder.HeaderWords + 18], 3);
        // Opaque box first (mesh 0), then glass from far (mesh 1, z = -5) to near (mesh 2, z = 2).
        Assert.Equal([0u, 1u, 2u], DrawField(words, 1));
        Assert.Equal([1u, 1u, 1u], DrawField(words, 4));
        Assert.Equal(2, resources.Pipelines.Count);
        Assert.Contains(resources.Pipelines, p => p.Blend && p.Cull && p.Topology == "triangle-list");
    }

    [Fact]
    public void BlendedDrawsFlipOrderWhenTheCameraMoves()
    {
        var (scene, _, _) = TwoGlassPanes();
        var resources = new GpuResources(scene);
        var camera = new OrbitCamera { Radius = 20, Alpha = -MathF.PI / 2, Beta = MathF.PI / 2 }; // behind, on -Z
        var words = MemoryMarshal.Cast<byte, float>(new FrameBuilder(scene, resources).Build(camera, 1, new SceneLighting())).ToArray();
        Assert.Equal([0u, 2u, 1u], DrawField(words, 1));
    }

    [Fact]
    public void EqualDrawsBecomeOneInstancedDrawAndCulledOnesDisappear()
    {
        var scene = FrameBenchmarkTests.Forest(100);
        var resources = new GpuResources(scene);
        var builder = new FrameBuilder(scene, resources);
        var everything = new OrbitCamera { Target = Vector3.Zero, Radius = 120, Beta = .1f, Far = 1000 };
        var words = MemoryMarshal.Cast<byte, float>(builder.Build(everything, 1, new SceneLighting())).ToArray();
        Assert.Equal(2u, U(words, 1));            // trunks and crowns: two instanced draws
        Assert.Equal([100u, 100u], DrawField(words, 4));
        Assert.Equal(2u, U(words, 5));            // shadow casters batched by mesh

        var close = new OrbitCamera { Target = new(-18, 1, -18), Radius = 6, Beta = 1.2f, Far = 30 };
        words = MemoryMarshal.Cast<byte, float>(builder.Build(close, 1, new SceneLighting())).ToArray();
        var drawn = DrawField(words, 4).Sum(c => (long)c);
        Assert.InRange(drawn, 1, 60);              // most of the forest is outside the view
        Assert.Equal(builder.LastInstances, (int)drawn);
    }

    [Fact]
    public void SkinnedObjectsCarryJointMatricesAndHiddenNodesAreSkipped()
    {
        var scene = GltfTests.SampleScene();
        scene.FindNode("camera")!.Visible = false;
        var resources = new GpuResources(scene);
        var words = MemoryMarshal.Cast<byte, float>(new FrameBuilder(scene, resources).Build(new OrbitCamera(), 1, new SceneLighting())).ToArray();
        // The scene has a spot light only: no directional light, so no shadow casters.
        Assert.Equal(0u, U(words, 5));
        Assert.Equal(1u, U(words, 2));
        Assert.Equal(2u, U(words, 3));
        Assert.Equal(1u, U(words, 4)); // one morph weight
        var info = FrameBuilder.HeaderWords + FrameBuilder.GlobalWords + 32;
        Assert.Equal(0u, U(words, info));     // joint offset
        Assert.Equal(1u, U(words, info + 1)); // skinned
        Assert.Equal(0u, U(words, info + 2)); // first morph row
        Assert.Equal(1u, U(words, info + 3)); // targets
        Assert.Equal(3u, U(words, info + 4)); // vertex count
        // Weight comes from the mesh default (0.25) because the node has none.
        Assert.Equal(.25f, words[FrameBuilder.HeaderWords + FrameBuilder.GlobalWords + FrameBuilder.ObjectWords + 2 * 16]);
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
        Assert.Equal([0, 1, -1, -1, 0], resources.Materials[1].Textures);
        Assert.Equal(MaterialBlock.Floats * 4, resources.Materials[1].Uniform.Length);
    }

    [Fact]
    public void MaterialBlockEncodesTheUvTransformLikeKhrTextureTransform()
    {
        var transform = new TextureTransform(new(.25f, .5f), .3f, new(2, 3));
        var material = new Material { BaseColorTexture = new TextureReference { Texture = new Texture { Image = new Image { Data = new byte[] { 1 } } }, Transform = transform } };
        var block = MemoryMarshal.Cast<byte, float>(MaterialBlock.Build(material)).ToArray();
        var uv = new Vector2(.7f, .2f);
        var expected = transform.Apply(uv);
        Assert.Equal(expected.X, block[16] * uv.X + block[17] * uv.Y + block[18], 4);
        Assert.Equal(expected.Y, block[20] * uv.X + block[21] * uv.Y + block[22], 4);
        Assert.Equal(1, block[24]);
    }

    [Fact]
    public void VertexStreamsFillDefaultsAndExpandStrips()
    {
        var strip = new MeshPrimitive { Topology = PrimitiveTopology.TriangleStrip, Positions = [new(0, 0, 0), new(1, 0, 0), new(0, 1, 0), new(1, 1, 0)] };
        var s = VertexStreams.Build(strip);
        Assert.Equal(6, s.IndexCount);
        Assert.Equal(4 * 12, s.Normals.Length);
        Assert.Equal(4 * 8, s.Uvs.Length);
        Assert.Equal(1f, MemoryMarshal.Cast<byte, float>(s.Colors)[3]);
        Assert.Equal(1f, MemoryMarshal.Cast<byte, float>(s.Weights)[0]);
        Assert.Equal("line-strip", VertexStreams.Topology(PrimitiveTopology.LineStrip));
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

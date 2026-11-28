using System.Text;
using Sufficit.Graphics.Animation;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Formats.Gltf;

namespace Sufficit.Graphics.Tests;

public class GltfTests
{
    // 1x1 red PNG.
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg==");

    internal static Scene SampleScene()
    {
        var scene = new Scene { Name = "sample" };
        var texture = new Texture { Name = "red", Image = new Image { Name = "red", Data = Png, MimeType = "image/png" }, Sampler = new Sampler { WrapS = TextureWrap.ClampToEdge } };
        var material = new Material
        {
            Name = "paint", BaseColorFactor = new(.5f, .6f, .7f, 1), MetallicFactor = .1f, RoughnessFactor = .4f,
            BaseColorTexture = new TextureReference { Texture = texture, Transform = new TextureTransform(new(.5f, 0), .25f, new(2, 2)) },
            EmissiveFactor = new(1, 0, 0), EmissiveStrength = 3, AlphaMode = AlphaMode.Mask, AlphaCutoff = .3f, DoubleSided = true
        };
        var primitive = new MeshPrimitive
        {
            Positions = [new(0, 0, 0), new(1, 0, 0), new(0, 1, 0)],
            Normals = [Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ],
            Indices = [0, 1, 2],
            Material = material,
            Joints = [new(0, 1, 0, 0), new(0, 1, 0, 0), new(1, 0, 0, 0)],
            Weights = [new(1, 0, 0, 0), new(.5f, .5f, 0, 0), new(1, 0, 0, 0)]
        };
        primitive.TexCoords.Add([new(0, 0), new(1, 0), new(0, 1)]);
        primitive.Targets.Add(new MorphTarget { Name = "smile", Positions = [Vector3.Zero, new(0, .1f, 0), Vector3.Zero] });
        var mesh = new Mesh { Name = "tri", MorphWeights = [.25f] };
        mesh.Primitives.Add(primitive);

        var root = scene.Add(new Node("root"));
        var hip = root.AddChild(new Node("hip") { Translation = new(0, 1, 0) });
        var knee = hip.AddChild(new Node("knee") { Translation = new(0, -.5f, 0) });
        var body = root.AddChild(new Node("body") { Mesh = mesh });
        var skin = new Skin { Name = "legs" };
        skin.Joints.AddRange([hip, knee]);
        skin.InverseBindMatrices = [Matrix4x4.CreateTranslation(0, -1, 0), Matrix4x4.CreateTranslation(0, -.5f, 0)];
        body.Skin = skin;
        root.AddChild(new Node("camera") { Translation = new(0, 1, 5), Camera = new Camera { Name = "eye", YFov = .9f, ZNear = .1f, ZFar = 100 } });
        root.AddChild(new Node("sun") { Light = new Light { Name = "sun", Kind = LightKind.Spot, Intensity = 5, Color = new(1, .9f, .8f), OuterConeAngle = .6f, InnerConeAngle = .2f } });

        var q = Quaternion.CreateFromAxisAngle(Vector3.UnitX, .5f);
        var walk = new AnimationClip { Name = "walk" };
        walk.Channels.Add(new AnimationChannel { Target = knee, Path = AnimationPath.Rotation, Sampler = new AnimationSampler { Times = [0, 1], Components = 4, Values = [0, 0, 0, 1, q.X, q.Y, q.Z, q.W] } });
        walk.Channels.Add(new AnimationChannel { Target = hip, Path = AnimationPath.Translation, Sampler = new AnimationSampler { Times = [0, .5f, 1], Components = 3, Interpolation = Interpolation.Step, Values = [0, 1, 0, 0, 1.1f, 0, 0, 1, 0] } });
        walk.Channels.Add(new AnimationChannel { Target = body, Path = AnimationPath.Weights, Sampler = new AnimationSampler { Times = [0, 1], Components = 1, Values = [0, 1] } });
        scene.Animations.Add(walk);
        return scene;
    }

    [Fact]
    public void GlbRoundTripPreservesTheSceneModel()
    {
        var glb = GltfWriter.ToGlb(SampleScene());
        Assert.Equal("glTF"u8.ToArray(), glb[..4]);
        Assert.Equal(0, glb.Length % 4);

        var scene = GltfReader.Read(glb);
        Assert.Equal("sample", scene.Name);
        Assert.Equal("Sufficit.Graphics", scene.Metadata["generator"]);
        var body = scene.FindNode("body")!;
        var primitive = body.Mesh!.Primitives.Single();
        Assert.Equal(new Vector3(1, 0, 0), primitive.Positions[1]);
        Assert.Equal([0u, 1, 2], primitive.Indices);
        Assert.Equal(new Vector2(0, 1), primitive.TexCoords[0][2]);
        Assert.Equal(new JointIndices(0, 1, 0, 0), primitive.Joints![1]);
        Assert.Equal(.5f, primitive.Weights![1].Y);
        Assert.Equal("smile", primitive.Targets.Single().Name);
        Assert.Equal(.1f, primitive.Targets[0].Positions![1].Y);
        Assert.Equal([.25f], body.Mesh.MorphWeights);

        var material = primitive.Material!;
        Assert.Equal("paint", material.Name);
        Assert.Equal(new Vector4(.5f, .6f, .7f, 1), material.BaseColorFactor);
        Assert.Equal(AlphaMode.Mask, material.AlphaMode);
        Assert.Equal(.3f, material.AlphaCutoff);
        Assert.Equal(3, material.EmissiveStrength);
        Assert.True(material.DoubleSided);
        Assert.Equal(TextureWrap.ClampToEdge, material.BaseColorTexture!.Texture.Sampler.WrapS);
        Assert.Equal(.25f, material.BaseColorTexture.Transform!.Value.Rotation);
        Assert.Equal(Png, material.BaseColorTexture.Texture.Image.Data.ToArray());
        Assert.Equal("image/png", material.BaseColorTexture.Texture.Image.MimeType);

        Assert.Equal(["hip", "knee"], body.Skin!.Joints.Select(j => j.Name));
        Assert.Equal(-.5f, body.Skin.InverseBindMatrices[1].M42);
        Assert.Equal(.9f, scene.FindNode("camera")!.Camera!.YFov);
        var light = scene.FindNode("sun")!.Light!;
        Assert.Equal(LightKind.Spot, light.Kind);
        Assert.Equal(.6f, light.OuterConeAngle);

        var walk = scene.FindAnimation("walk")!;
        Assert.Equal(3, walk.Channels.Count);
        Assert.Equal(Interpolation.Step, walk.Channels[1].Sampler.Interpolation);
        walk.Apply(.5f);
        Assert.Equal(1.1f, scene.FindNode("hip")!.Translation.Y, 4);
        Assert.Equal(.5f, body.MorphWeights![0], 4);
    }

    [Fact]
    public void ReadsEmbeddedJsonWithSparseQuantizedAndExtensions()
    {
        // Buffer: 3 float positions (36 bytes), 3 normalized ubyte UV pairs padded to 8 bytes, 1 sparse index (ushort, padded) + 1 sparse VEC3.
        var data = new List<byte>();
        foreach (var f in new float[] { 0, 0, 0, 1, 0, 0, 0, 1, 0 }) data.AddRange(BitConverter.GetBytes(f));
        data.AddRange([0, 0, 255, 0, 0, 255, 0, 0]);
        data.AddRange([2, 0, 0, 0]);
        foreach (var f in new float[] { 0, 2, 0 }) data.AddRange(BitConverter.GetBytes(f));
        var base64 = Convert.ToBase64String(data.ToArray());
        var json = $$"""
        {
          "asset": { "version": "2.0", "generator": "hand" },
          "extensionsUsed": ["KHR_mesh_quantization", "KHR_materials_unlit", "KHR_texture_transform"],
          "extensionsRequired": ["KHR_mesh_quantization"],
          "buffers": [{ "byteLength": {{data.Count}}, "uri": "data:application/octet-stream;base64,{{base64}}" }],
          "bufferViews": [
            { "buffer": 0, "byteOffset": 0, "byteLength": 36 },
            { "buffer": 0, "byteOffset": 36, "byteLength": 6 },
            { "buffer": 0, "byteOffset": 44, "byteLength": 2 },
            { "buffer": 0, "byteOffset": 48, "byteLength": 12 }
          ],
          "accessors": [
            { "bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3",
              "sparse": { "count": 1, "indices": { "bufferView": 2, "componentType": 5123 }, "values": { "bufferView": 3 } } },
            { "bufferView": 1, "componentType": 5121, "normalized": true, "count": 3, "type": "VEC2" }
          ],
          "images": [{ "uri": "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg==" }],
          "textures": [{ "source": 0 }],
          "materials": [{ "name": "flat", "extensions": { "KHR_materials_unlit": {} },
            "pbrMetallicRoughness": { "baseColorTexture": { "index": 0, "extensions": { "KHR_texture_transform": { "scale": [3, 3], "texCoord": 0 } } } } }],
          "meshes": [{ "primitives": [{ "attributes": { "POSITION": 0, "TEXCOORD_0": 1 }, "material": 0 }] }],
          "nodes": [{ "mesh": 0, "matrix": [2,0,0,0, 0,2,0,0, 0,0,2,0, 5,6,7,1] }],
          "scenes": [{ "nodes": [0] }],
          "scene": 0
        }
        """;
        var scene = GltfReader.Read(Encoding.UTF8.GetBytes(json));
        var node = scene.Nodes.Single();
        Assert.Equal(new Vector3(5, 6, 7), node.Translation);
        Assert.Equal(new Vector3(2, 2, 2), node.Scale);
        var p = node.Mesh!.Primitives.Single();
        Assert.Equal(new Vector3(0, 2, 0), p.Positions[2]);
        Assert.Equal(new Vector2(1, 0), p.TexCoords[0][1]);
        Assert.NotNull(p.Normals); // generated
        Assert.True(p.Material!.Unlit);
        Assert.Equal(new Vector2(3, 3), p.Material.BaseColorTexture!.Transform!.Value.Scale);
        Assert.Equal("image/png", p.Material.BaseColorTexture.Texture.Image.MimeType);
    }

    [Fact]
    public void RejectsUnsupportedRequiredExtensionsAndBadVersions()
    {
        var draco = """{ "asset": { "version": "2.0" }, "extensionsRequired": ["KHR_draco_mesh_compression"] }""";
        var e = Assert.Throws<GltfException>(() => GltfReader.Read(Encoding.UTF8.GetBytes(draco)));
        Assert.Contains("KHR_draco_mesh_compression", e.Message);
        Assert.Throws<GltfException>(() => GltfReader.Read("""{ "asset": { "version": "1.0" } }"""u8));
        Assert.Throws<GltfException>(() => GltfReader.Read("""{ "asset": { "version": "2.0" }, "nodes": [{ "mesh": 3 }] }"""u8));
    }

    [Fact]
    public void LoadsExternalBuffersRelativeToTheFile()
    {
        var directory = Directory.CreateTempSubdirectory("sg-gltf-");
        try
        {
            var positions = new float[] { 0, 0, 0, 1, 0, 0, 0, 0, 1 };
            File.WriteAllBytes(Path.Combine(directory.FullName, "geo metry.bin"), positions.SelectMany(BitConverter.GetBytes).ToArray());
            File.WriteAllText(Path.Combine(directory.FullName, "model.gltf"), """
            { "asset": { "version": "2.0" },
              "buffers": [{ "byteLength": 36, "uri": "geo%20metry.bin" }],
              "bufferViews": [{ "buffer": 0, "byteLength": 36 }],
              "accessors": [{ "bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3" }],
              "meshes": [{ "primitives": [{ "attributes": { "POSITION": 0 } }] }],
              "nodes": [{ "name": "a", "mesh": 0 }] }
            """);
            var scene = GltfReader.Load(Path.Combine(directory.FullName, "model.gltf"));
            Assert.Equal("model", scene.Name);
            Assert.Equal(new Vector3(0, 0, 1), scene.Nodes.Single().Mesh!.Primitives[0].Positions[2]);
            Assert.Equal(1, scene.CountTriangles());
        }
        finally { directory.Delete(true); }
    }
}

using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

// C21: the scene shader is specialised per pipeline (material bits in the pipeline key, scene bits in header word 41).
public class ShaderFeatureTests
{
    private const ShaderFeatures Core = ShaderFeatures.CoreMapSpecialization;

    [Fact]
    public void APlainMaterialOmitsAllCoreReads()
    {
        Assert.Equal(Core, ShaderFeatureSet.Of(null));
        Assert.Equal(Core, ShaderFeatureSet.Of(new Material { BaseColorFactor = new(.5f, .5f, .5f, 1), RoughnessFactor = .4f }));
    }

    [Fact]
    public void EachExtensionTurnsOnItsBit()
    {
        Assert.Equal(Core | ShaderFeatures.Mask, ShaderFeatureSet.Of(new Material { AlphaMode = AlphaMode.Mask }));
        Assert.Equal(Core, ShaderFeatureSet.Of(new Material { AlphaMode = AlphaMode.Blend }));
        Assert.Equal(Core | ShaderFeatures.Transmission, ShaderFeatureSet.Of(new Material { TransmissionFactor = 1 }));
        Assert.Equal(Core | ShaderFeatures.DiffuseTransmission, ShaderFeatureSet.Of(new Material { DiffuseTransmissionFactor = .5f }));
        Assert.Equal(Core | ShaderFeatures.Clearcoat, ShaderFeatureSet.Of(new Material { ClearcoatFactor = 1 }));
        Assert.Equal(Core | ShaderFeatures.Sheen, ShaderFeatureSet.Of(new Material { SheenColorFactor = new(1, 0, 0) }));
        Assert.Equal(Core | ShaderFeatures.Iridescence, ShaderFeatureSet.Of(new Material { IridescenceFactor = 1 }));
        Assert.Equal(Core | ShaderFeatures.Anisotropy, ShaderFeatureSet.Of(new Material { AnisotropyStrength = .5f }));
        var image = new Image { Data = new byte[] { 1, 2, 3 }, MimeType = "image/png" };
        var coated = new Material { ClearcoatFactor = 1, ClearcoatTexture = new TextureReference { Texture = new Texture { Image = image } } };
        Assert.Equal(Core | ShaderFeatures.Clearcoat | ShaderFeatures.ExtensionTextures, ShaderFeatureSet.Of(coated));
    }

    [Fact]
    public void PopulatedCoreMapsAddTheirBits()
    {
        var map = new TextureReference { Texture = new Texture { Image = Image.FromPixels(1, 1, new byte[] { 255, 255, 255, 255 }) } };
        var empty = new TextureReference { Texture = new Texture { Image = new Image() } };
        Assert.Equal(Core, ShaderFeatureSet.Of(new Material { BaseColorTexture = empty }));
        Assert.Equal(Core | ShaderFeatures.BaseColorMap, ShaderFeatureSet.Of(new Material { BaseColorTexture = map }));
        Assert.Equal(Core | ShaderFeatures.MetallicRoughnessMap, ShaderFeatureSet.Of(new Material { MetallicRoughnessTexture = map }));
        Assert.Equal(Core | ShaderFeatures.NormalMap, ShaderFeatureSet.Of(new Material { NormalTexture = map }));
        Assert.Equal(Core | ShaderFeatures.OcclusionMap, ShaderFeatureSet.Of(new Material { OcclusionTexture = map }));
        Assert.Equal(Core | ShaderFeatures.EmissiveMap, ShaderFeatureSet.Of(new Material { EmissiveTexture = map }));
    }

    [Fact]
    public void MaterialsWithOtherFeaturesGetTheirOwnPipeline()
    {
        var scene = new Scene();
        var plain = new Material { Name = "plain" };
        var coat = new Material { Name = "coat", ClearcoatFactor = 1 };
        scene.Add(new Node("a") { Mesh = MeshBuilder.ToMesh("a", MeshBuilder.Box(Vector3.One, plain)) });
        scene.Add(new Node("b") { Mesh = MeshBuilder.ToMesh("b", MeshBuilder.Box(Vector3.One, coat)) });
        var resources = new GpuResources(scene);
        Assert.Equal(2, resources.Pipelines.Count);
        Assert.Contains(resources.Pipelines, p => p.Features == (Core | ShaderFeatures.StillVertices));
        Assert.Contains(resources.Pipelines, p => p.Features == (Core | ShaderFeatures.Clearcoat | ShaderFeatures.StillVertices));
    }

    [Fact]
    public void OnlyPartsThatNeverDeformGetStillVertices()
    {
        var scene = new Scene();
        var (plain, windy) = (new Material { Name = "plain" }, new Material { Name = "windy", WindResponse = 1 });
        var rock = new Node("rock") { Mesh = MeshBuilder.ToMesh("rock", MeshBuilder.Box(Vector3.One, plain)) };
        // The trunk has no wind response of its own, but bends with the leaves under the same root.
        var trunk = new Node("trunk") { Mesh = MeshBuilder.ToMesh("trunk", MeshBuilder.Box(Vector3.One, plain)) };
        var leaves = new Node("leaves") { Mesh = MeshBuilder.ToMesh("leaves", MeshBuilder.Box(Vector3.One, windy)) };
        var plant = new Node("plant");
        plant.AddChild(trunk);
        plant.AddChild(leaves);
        scene.Add(rock);
        scene.Add(plant);
        var resources = new GpuResources(scene);
        var frame = new FrameBuilder(scene, resources, scene);
        Assert.True(Still(resources, frame, rock));
        Assert.False(Still(resources, frame, trunk));
        Assert.False(Still(resources, frame, leaves));

        // Edited in place: these values are not in the material uniform, so the table must notice them by itself.
        windy.WindResponse = 0;
        Assert.True(Still(resources, frame, trunk));
        plain.PressResponse = 1;
        Assert.False(Still(resources, frame, rock));
        plain.PressResponse = 0;
        plain.GroundCoverRange = 8;
        Assert.False(Still(resources, frame, rock));
        plain.GroundCoverRange = 0;
        Assert.True(Still(resources, frame, rock));
        rock.Skin = new Skin();
        Assert.False(Still(resources, frame, rock));
    }

    // Builds a frame first, so the resources follow the live edits.
    private static bool Still(GpuResources resources, FrameBuilder frame, Node node)
    {
        frame.BuildPacket(new OrbitCamera { Radius = 6 }, 1, new SceneLighting(), true);
        var primitive = node.Mesh!.Primitives[0];
        return (resources.Pipelines[resources.PipelineId(node, primitive, primitive.Material)].Features & ShaderFeatures.StillVertices) != 0;
    }

    [Fact]
    public void TheHeaderCarriesTheSceneFeatures()
    {
        var box = TestScenes.Box();
        // The default sun casts cascaded shadows; without them the lookup leaves the shader.
        Assert.Equal((uint)ShaderFeatures.SunShadows, SceneWord(box, new SceneLighting()));
        Assert.Equal(0u, SceneWord(box, new SceneLighting { Shadows = false }));
        Assert.Equal((uint)ShaderFeatures.DebugViews, SceneWord(box, new SceneLighting { Shadows = false, DebugView = DebugView.BaseColor }));
        Assert.Equal(0u, SceneWord(box, new SceneLighting { DebugView = DebugView.SunUnshadowed }));
        Assert.Equal((uint)ShaderFeatures.SunShadows, SceneWord(box, new SceneLighting { DebugView = DebugView.AmbientUnsampled }));
        var everything = SceneWord(TestScenes.Everything(), new SceneLighting());
        Assert.True((everything & (uint)ShaderFeatures.LocalLights) != 0);
        Assert.True((everything & (uint)ShaderFeatures.LocalShadows) != 0);
        // Scene bits never overlap material bits.
        Assert.Equal(0u, everything & ~(uint)ShaderFeatureSet.SceneBits);
    }

    [Fact]
    public void HiddenLocalLightsAreLikelyFeatures()
    {
        // C22: header word 42 names the scene bits that may turn on, so the executors compile them ahead of time.
        var box = TestScenes.Box();
        Assert.Equal(0u, LikelyWord(box, new SceneLighting()));
        box.Nodes[0].AddChild(new Node("lamp") { Visible = false, Light = new Light { Kind = LightKind.Point, Intensity = 20, Range = 8 } });
        Assert.Equal((uint)ShaderFeatures.SunShadows, SceneWord(box, new SceneLighting()));
        Assert.Equal((uint)(ShaderFeatures.LocalLights | ShaderFeatures.LocalShadows), LikelyWord(box, new SceneLighting()));
        Assert.Equal((uint)ShaderFeatures.LocalLights, LikelyWord(box, new SceneLighting { Shadows = false }));
        Assert.Equal((uint)ShaderFeatures.LocalLights, LikelyWord(box, new SceneLighting { PointShadows = 0 }));
        Assert.Equal(52, FrameBuilder.HeaderWords);
    }

    [Fact]
    public void EveryBitHasItsWgslConstantAndIsUsed()
    {
        var scene = WgslShaders.Scene;
        Assert.Contains("override features: u32 = 0xFFFFFFFFu;", scene, StringComparison.Ordinal);
        foreach (var value in Enum.GetValues<ShaderFeatures>())
        {
            if (value is ShaderFeatures.None or ShaderFeatures.All) continue;
            var name = string.Concat(value.ToString().Select((c, i) => i > 0 && char.IsUpper(c) ? "_" + c : char.ToUpperInvariant(c).ToString()));
            Assert.Contains($"const F_{name} = {(uint)value}u;", scene, StringComparison.Ordinal);
            // The vertex stage has its own override: "features" defaults to every bit, which would stop the deformation.
            var use = value == ShaderFeatures.StillVertices ? "if (stillVertices != 0u)" : $"feature(F_{name})";
            Assert.Contains(use, scene, StringComparison.Ordinal);
        }
    }

    private static uint SceneWord(Scene scene, SceneLighting lighting) => Word(scene, lighting, 41);

    private static uint LikelyWord(Scene scene, SceneLighting lighting) => Word(scene, lighting, 42);

    private static uint Word(Scene scene, SceneLighting lighting, int word)
    {
        var frame = new FrameBuilder(scene, new GpuResources(scene, scene.Water), scene);
        return (uint)new PacketReader(frame.Build(new OrbitCamera { Radius = 9, Beta = 1.15f }, 1.4f, lighting)).Header(word);
    }
}

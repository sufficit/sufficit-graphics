using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Formats.Gltf;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.Tests;

public class GltfMaterialExtensionTests
{
    [Fact]
    public void PbrExtensionsRoundTripThroughGlb()
    {
        var glass = new Material
        {
            Name = "glass", Ior = 1.33f, SpecularFactor = .8f, SpecularColorFactor = new(1, .9f, .8f), ClearcoatFactor = .7f,
            ClearcoatRoughnessFactor = .1f, SheenColorFactor = new(.3f, .2f, .1f), SheenRoughnessFactor = .5f, TransmissionFactor = .9f,
            ThicknessFactor = .2f, AttenuationDistance = .5f, AttenuationColor = new(.8f, .9f, 1)
        };
        var scene = new Scene();
        scene.Add(new Node { Mesh = MeshBuilder.ToMesh("m", MeshBuilder.Box(Vector3.One, glass)) });
        var m = GltfReader.Read(GltfWriter.ToGlb(scene)).Materials.Single();
        Assert.Equal(1.33f, m.Ior);
        Assert.Equal(.8f, m.SpecularFactor);
        Assert.Equal(new Vector3(1, .9f, .8f), m.SpecularColorFactor);
        Assert.Equal(.7f, m.ClearcoatFactor);
        Assert.Equal(.1f, m.ClearcoatRoughnessFactor);
        Assert.Equal(new Vector3(.3f, .2f, .1f), m.SheenColorFactor);
        Assert.Equal(.5f, m.SheenRoughnessFactor);
        Assert.Equal(.9f, m.TransmissionFactor);
        Assert.Equal(.2f, m.ThicknessFactor);
        Assert.Equal(.5f, m.AttenuationDistance);
        Assert.Empty(m.Extras);
    }

    [Fact]
    public void ExtensionTexturesRoundTripThroughGlb()
    {
        var texture = new Texture { Image = new Image { Data = new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 0, 0, 0, 0 } } };
        TextureReference Use(int set = 0) => new() { Texture = texture, TexCoord = set };
        var material = new Material
        {
            TransmissionFactor = 1, TransmissionTexture = Use(), ThicknessFactor = 1, ThicknessTexture = Use(1),
            SpecularTexture = Use(), SpecularColorTexture = Use(), ClearcoatFactor = 1, ClearcoatTexture = Use(),
            ClearcoatRoughnessTexture = Use(), ClearcoatNormalTexture = new() { Texture = texture, Scale = .5f },
            SheenColorFactor = Vector3.One, SheenColorTexture = Use(), SheenRoughnessTexture = Use()
        };
        var scene = new Scene();
        scene.Add(new Node { Mesh = MeshBuilder.ToMesh("m", MeshBuilder.Box(Vector3.One, material)) });
        var m = GltfReader.Read(GltfWriter.ToGlb(scene)).Materials.Single();
        Assert.Equal(9, m.TextureReferences().Count());
        Assert.Equal(1, m.ThicknessTexture!.TexCoord);
        Assert.Equal(.5f, m.ClearcoatNormalTexture!.Scale);
        Assert.NotNull(m.SheenRoughnessTexture);
        Assert.NotNull(m.SpecularColorTexture);
        Assert.Single(m.TextureReferences().Select(r => r.Texture).Distinct());
    }

    [Fact]
    public void IridescenceAnisotropyAndDispersionRoundTripThroughGlb()
    {
        var texture = new Texture { Image = new Image { Data = new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 0, 0, 0, 0 } } };
        var material = new Material
        {
            IridescenceFactor = .8f, IridescenceIor = 1.5f, IridescenceThicknessMinimum = 50, IridescenceThicknessMaximum = 600,
            IridescenceTexture = new() { Texture = texture }, IridescenceThicknessTexture = new() { Texture = texture },
            AnisotropyStrength = .6f, AnisotropyRotation = 1.2f, AnisotropyTexture = new() { Texture = texture }, Dispersion = .4f
        };
        var scene = new Scene();
        scene.Add(new Node { Mesh = MeshBuilder.ToMesh("m", MeshBuilder.Box(Vector3.One, material)) });
        var m = GltfReader.Read(GltfWriter.ToGlb(scene)).Materials.Single();
        Assert.Equal(.8f, m.IridescenceFactor);
        Assert.Equal(1.5f, m.IridescenceIor);
        Assert.Equal(50, m.IridescenceThicknessMinimum);
        Assert.Equal(600, m.IridescenceThicknessMaximum);
        Assert.NotNull(m.IridescenceTexture);
        Assert.NotNull(m.IridescenceThicknessTexture);
        Assert.Equal(.6f, m.AnisotropyStrength);
        Assert.Equal(1.2f, m.AnisotropyRotation);
        Assert.NotNull(m.AnisotropyTexture);
        Assert.Equal(.4f, m.Dispersion);
        Assert.Empty(m.Extras);
    }

    [Fact]
    public void SpecularGlossinessIsConvertedToMetallicRoughness()
    {
        var json = """
            { "asset": { "version": "2.0" }, "extensionsRequired": ["KHR_materials_pbrSpecularGlossiness"],
              "images": [{ "uri": "data:image/png;base64,iVBORw0KGgo=" }], "textures": [{ "source": 0 }],
              "materials": [{ "pbrMetallicRoughness": { "metallicFactor": 1 }, "extensions": { "KHR_materials_pbrSpecularGlossiness": {
                "diffuseFactor": [0.5, 0.25, 1, 0.75], "specularFactor": [0.02, 0.04, 1], "glossinessFactor": 0.75,
                "specularGlossinessTexture": { "index": 0 } } } }] }
            """u8;
        var m = GltfReader.Read(json).Materials.Single();
        Assert.Equal(new Vector4(.5f, .25f, 1, .75f), m.BaseColorFactor);
        Assert.Equal(0, m.MetallicFactor);
        Assert.Equal(.25f, m.RoughnessFactor, 5);
        Assert.Equal(.5f, m.SpecularColorFactor.X, 5);   // F0 = 0.04 * colour = 0.02
        Assert.Equal(25, m.SpecularColorFactor.Z, 4);
        Assert.Same(m.SpecularColorTexture!.Texture, m.GlossinessTexture!.Texture);
        Assert.Empty(m.Extras);

        var scene = new Scene();
        scene.Add(new Node { Mesh = MeshBuilder.ToMesh("m", MeshBuilder.Box(Vector3.One, m)) });
        var back = GltfReader.Read(GltfWriter.ToGlb(scene)).Materials.Single();
        Assert.NotNull(back.GlossinessTexture);
        Assert.Equal(.25f, back.RoughnessFactor, 5);
        Assert.Equal(m.SpecularColorFactor.Z, back.SpecularColorFactor.Z, 3);
    }

    [Fact]
    public void RequiredPbrExtensionsAreAccepted()
    {
        var json = """
            { "asset": { "version": "2.0" }, "extensionsRequired": ["KHR_materials_transmission", "KHR_materials_volume"],
              "materials": [{ "extensions": { "KHR_materials_transmission": { "transmissionFactor": 1 } } }] }
            """u8;
        Assert.Equal(1, GltfReader.Read(json).Materials.Single().TransmissionFactor);
    }
}

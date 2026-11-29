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
    public void RequiredPbrExtensionsAreAccepted()
    {
        var json = """
            { "asset": { "version": "2.0" }, "extensionsRequired": ["KHR_materials_transmission", "KHR_materials_volume"],
              "materials": [{ "extensions": { "KHR_materials_transmission": { "transmissionFactor": 1 } } }] }
            """u8;
        Assert.Equal(1, GltfReader.Read(json).Materials.Single().TransmissionFactor);
    }
}

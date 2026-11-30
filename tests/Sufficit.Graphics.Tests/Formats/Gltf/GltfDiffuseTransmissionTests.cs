using System.Numerics;
using System.Runtime.InteropServices;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Formats.Gltf;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

// C20 V2: KHR_materials_diffuse_transmission in the reader, the writer and the material uniform.
public class GltfDiffuseTransmissionTests
{
    private static Texture NewTexture() => new() { Image = new Image { Data = new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 0, 0, 0, 0 } } };

    [Fact]
    public void FactorsAndTexturesRoundTripThroughGlb()
    {
        var (strength, colour) = (NewTexture(), NewTexture());
        var material = new Material
        {
            Name = "leaf", DiffuseTransmissionFactor = .4f, DiffuseTransmissionColorFactor = new(.2f, .9f, .1f),
            DiffuseTransmissionTexture = new() { Texture = strength }, DiffuseTransmissionColorTexture = new() { Texture = colour, TexCoord = 1 }
        };
        var scene = new Scene();
        scene.Add(new Node { Mesh = MeshBuilder.ToMesh("m", MeshBuilder.Box(Vector3.One, material)) });
        var glb = GltfWriter.ToGlb(scene);
        Assert.Contains(GltfExtensions.MaterialsDiffuseTransmission, System.Text.Encoding.UTF8.GetString(glb));
        var m = GltfReader.Read(glb).Materials.Single();
        Assert.Equal(.4f, m.DiffuseTransmissionFactor);
        Assert.Equal(new Vector3(.2f, .9f, .1f), m.DiffuseTransmissionColorFactor);
        Assert.NotNull(m.DiffuseTransmissionTexture);
        Assert.Equal(1, m.DiffuseTransmissionColorTexture!.TexCoord);
        Assert.NotSame(m.DiffuseTransmissionTexture!.Texture, m.DiffuseTransmissionColorTexture.Texture);
        Assert.Empty(m.Extras);
        // Defaults: no extension is written for a material without diffuse transmission.
        var plain = new Scene();
        plain.Add(new Node { Mesh = MeshBuilder.ToMesh("m", MeshBuilder.Box(Vector3.One)) });
        Assert.DoesNotContain(GltfExtensions.MaterialsDiffuseTransmission, System.Text.Encoding.UTF8.GetString(GltfWriter.ToGlb(plain)));
        Assert.Equal(Vector3.One, new Material().DiffuseTransmissionColorFactor);
    }

    [Fact]
    public void TheUniformCarriesTheFactorsAndTwoSlots()
    {
        var texture = NewTexture();
        var material = new Material
        {
            DiffuseTransmissionFactor = 1.5f, DiffuseTransmissionColorFactor = new(.84f, .8f, .74f),
            // One image read as strength (alpha, either encoding) and as colour (sRGB): they share a unit.
            DiffuseTransmissionTexture = new() { Texture = texture }, DiffuseTransmissionColorTexture = new() { Texture = texture }
        };
        var block = MemoryMarshal.Cast<byte, float>(MaterialBlock.Build(material)).ToArray();
        Assert.Equal([.84f, .8f, .74f, 1f], block[52..56]);       // clamped to 0..1
        float Unit(int slot) => block[MaterialBlock.SlotTable + slot * 8 + 7];
        Assert.True(Unit(18) >= 0);
        Assert.Equal(Unit(18), Unit(19));
        Assert.Same(texture.Image, material.TextureReferences().Last().Texture.Image);
        var scene = new Scene();
        scene.Add(new Node { Mesh = MeshBuilder.ToMesh("m", MeshBuilder.Box(Vector3.One, material)) });
        var resources = new GpuResources(scene);
        Assert.True(resources.Textures[resources.Materials[1].Textures[5 + (int)Unit(19)]].Srgb);
    }

    [SkippableTheory]
    [Trait(TestCategory.Name, TestCategory.Samples)]
    [InlineData("DiffuseTransmissionTest")]
    [InlineData("DiffuseTransmissionTeacup")]
    [InlineData("DiffuseTransmissionPlant")]
    public void TheKhronosSamplesReadAndRoundTrip(string model)
    {
        var scene = GltfReader.Load(SampleAssets.Require("khronos", model, "glTF-Binary", model + ".glb"));
        var translucent = scene.Materials.Where(m => m.DiffuseTransmissionFactor > 0).ToArray();
        Assert.NotEmpty(translucent);
        Assert.All(scene.Materials, m => Assert.False(m.Extras.ContainsKey(GltfExtensions.MaterialsDiffuseTransmission)));
        var again = GltfReader.Read(GltfWriter.ToGlb(scene)).Materials.Where(m => m.DiffuseTransmissionFactor > 0).ToArray();
        Assert.Equal(translucent.Select(Describe).Order(), again.Select(Describe).Order());   // the writer orders materials by use
    }

    private static string Describe(Material m) => FormattableString.Invariant(
        $"{m.Name} {m.DiffuseTransmissionFactor} {m.DiffuseTransmissionColorFactor} {m.DiffuseTransmissionTexture is not null} {m.DiffuseTransmissionColorTexture is not null}");
}

using System.Runtime.InteropServices;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

public class WebGpuMaterialTextureTests
{
    private static Texture NewTexture() => new() { Image = new Image { Data = new byte[] { 1 } } };

    [Fact]
    public void ExtensionSlotsShareUnitsByTextureAndEncoding()
    {
        var packed = NewTexture();
        var sheen = NewTexture();
        var material = new Material
        {
            ClearcoatFactor = 1, ClearcoatTexture = new() { Texture = packed }, ClearcoatRoughnessTexture = new() { Texture = packed },
            SheenColorFactor = Vector3.One, SheenColorTexture = new() { Texture = sheen }, SheenRoughnessTexture = new() { Texture = sheen, TexCoord = 1 },
            // The same image as colour (sRGB) and as data (linear) needs two uploads, so two units.
            SpecularColorTexture = new() { Texture = packed }
        };
        var scene = new Scene();
        scene.Add(new Node { Mesh = MeshBuilder.ToMesh("m", MeshBuilder.Box(Vector3.One, material)) });
        var resources = new GpuResources(scene);
        var ids = resources.Materials[1].Textures;
        Assert.Equal(GpuResources.TextureBindings, ids.Length);
        Assert.Equal([-1, -1, -1, -1, -1], ids[..5]);
        Assert.Equal(3, ids.Skip(5).Count(id => id >= 0));

        var block = MemoryMarshal.Cast<byte, float>(MaterialBlock.Build(material)).ToArray();
        float Unit(int slot) => block[MaterialBlock.SlotTable + slot * 8 + 7];
        float Set(int slot) => block[MaterialBlock.SlotTable + slot * 8 + 3];
        Assert.Equal(-1, Unit(5));                 // no transmission map
        Assert.Equal(Unit(9), Unit(10));           // clear coat strength and roughness share one unit
        Assert.Equal(Unit(12), Unit(13));          // so do sheen colour and roughness
        Assert.NotEqual(Unit(8), Unit(9));         // specular colour is sRGB: its own unit
        Assert.Equal(1, Set(13));
        Assert.Equal(resources.Textures[ids[5 + (int)Unit(9)]].Texture, packed);
        Assert.False(resources.Textures[ids[5 + (int)Unit(9)]].Srgb);
        Assert.True(resources.Textures[ids[5 + (int)Unit(8)]].Srgb);
    }

    [Fact]
    public void SpecularGlossinessTextureUsesOneUnitForColourAndGlossiness()
    {
        var texture = NewTexture();
        var material = new Material { SpecularColorTexture = new() { Texture = texture }, GlossinessTexture = new() { Texture = texture } };
        var block = MemoryMarshal.Cast<byte, float>(MaterialBlock.Build(material)).ToArray();
        Assert.Equal(0, block[MaterialBlock.SlotTable + 8 * 8 + 7]);
        Assert.Equal(0, block[MaterialBlock.SlotTable + 17 * 8 + 7]);
        var scene = new Scene();
        scene.Add(new Node { Mesh = MeshBuilder.ToMesh("m", MeshBuilder.Box(Vector3.One, material)) });
        var resources = new GpuResources(scene);
        Assert.Single(resources.Textures);
        Assert.True(resources.Textures[0].Srgb);
    }

    [Fact]
    public void RefreshKeepsAnUnchangedTransformedMaterial()
    {
        var texture = NewTexture();
        var material = new Material
        {
            BaseColorTexture = new() { Texture = texture, TexCoord = 1, Transform = new(new(.705f, .285f), MathF.PI / 2, new(.35f, .35f)) },
            ClearcoatFactor = 1, ClearcoatTexture = new() { Texture = texture }
        };
        var scene = new Scene();
        scene.Add(new Node { Mesh = MeshBuilder.ToMesh("m", MeshBuilder.Box(Vector3.One, material)) });
        var resources = new GpuResources(scene);
        var uploaded = resources.Materials[1].Uniform;
        for (var frame = 0; frame < 3; frame++) Assert.False(resources.RefreshMaterials());
        Assert.Same(uploaded, resources.Materials[1].Uniform);
        var block = MemoryMarshal.Cast<byte, float>(uploaded).ToArray();
        Assert.Equal(.705f, block[MaterialBlock.SlotTable + 2], 4);
        Assert.Equal(1, block[MaterialBlock.SlotTable + 3]);
    }

    [Fact]
    public void ExtensionUnitsAreLimitedToFive()
    {
        var material = new Material
        {
            TransmissionTexture = new() { Texture = NewTexture() }, ThicknessTexture = new() { Texture = NewTexture() },
            SpecularTexture = new() { Texture = NewTexture() }, SpecularColorTexture = new() { Texture = NewTexture() },
            ClearcoatTexture = new() { Texture = NewTexture() }, ClearcoatRoughnessTexture = new() { Texture = NewTexture() },
            ClearcoatNormalTexture = new() { Texture = NewTexture() }
        };
        var block = MemoryMarshal.Cast<byte, float>(MaterialBlock.Build(material)).ToArray();
        var units = Enumerable.Range(5, 7).Select(slot => block[MaterialBlock.SlotTable + slot * 8 + 7]).ToArray();
        Assert.Equal([0, 1, 2, 3, 4, -1, -1], units);
    }

    [Fact]
    public void SceneShaderStaysWithinTheSampledTextureLimit()
    {
        // WebGPU guarantees 16 sampled textures per shader stage; the executor requests no higher limit.
        var textures = System.Text.RegularExpressions.Regex.Matches(WgslShaders.Scene, @"var \w+\s*:\s*texture_").Count;
        Assert.True(textures <= 16, $"The scene shader declares {textures} textures.");
        Assert.Equal(16, textures);   // the extension units use exactly the remaining budget
    }
}

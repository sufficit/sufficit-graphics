using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Viewer;
using Sufficit.Graphics.WebGpu;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// C30: how a layered terrain material is packed (slots, units, encodings, terrain words), its shader feature bit, and
/// the GPU memory it saves against per-chunk textures composed on the CPU.
/// </summary>
public class TerrainMaterialTests(ITestOutputHelper output)
{
    private static TextureReference Ref(string name, int size = 4, TextureWrap wrap = TextureWrap.Repeat) => new()
    {
        Texture = new Texture
        {
            Name = name, Image = Image.FromRgba(size, size, new byte[size * size * 4], name),
            Sampler = new Sampler { WrapS = wrap, WrapT = wrap }
        }
    };

    private static Material Terrain(int layers, bool normals = true, bool splat = true)
    {
        var terrain = new TerrainLayers { Splat = splat ? Ref("splat", wrap: TextureWrap.ClampToEdge) : null, HeightBlend = .3f };
        for (var i = 0; i < layers; i++)
            terrain.Layers.Add(new TerrainLayer
            {
                BaseColor = Ref($"albedo{i}"), Normal = normals ? Ref($"normal{i}") : null, Color = new Vector3(.1f * (i + 1), .5f, 1),
                Roughness = .2f * (i + 1), Metallic = i == 3 ? 1 : 0, Scale = new Vector2(i + 2, 2 * i + 3), HeightScale = 2, HeightOffset = .1f * i
            });
        return new Material { Name = "ground", Terrain = terrain };
    }

    private static float[] Block(Material material)
    {
        var block = new float[MaterialBlock.Floats];
        MaterialBlock.Write(material, block);
        return block;
    }

    [Fact]
    public void FourLayersPackIntoTheSlotsTheShaderAlreadySamples()
    {
        var material = Terrain(4);
        var block = Block(material);
        float Slot(int slot, int word) => block[MaterialBlock.SlotTable + slot * 8 + word];
        // Base colours in core slots 0 to 3, bound, their transforms scaled by the layer's repeats.
        for (var layer = 0; layer < 4; layer++)
        {
            Assert.Equal(1, Slot(layer, 7));
            Assert.Equal(layer + 2, Slot(layer, 0), 4);
            Assert.Equal(2 * layer + 3, Slot(layer, 5), 4);
        }
        // Normals: layer 0 in core slot 4, layers 1 to 3 in extension slots 5, 6 and 9 with their own units; the splat in 12.
        Assert.Equal(1, Slot(4, 7));
        Assert.Equal(2, Slot(4, 0), 4);
        var units = new[] { 5, 6, 9, 12 }.Select(slot => Slot(slot, 7)).ToArray();
        Assert.Equal([0, 1, 2, 3], units);
        Assert.Equal(5, Slot(9, 0), 4); // layer 3's normal repeats with it
        Assert.Equal(1, Slot(12, 0), 4); // the splat follows TEXCOORD_0 as it is
        // The core "has" flags stay zero: the standard paths leave the layers' texels alone.
        Assert.Equal(0, block[24] + block[25] + block[26] + block[27] + block[28]);
        // Terrain words: count, height blend, splat, base colour mask; per layer colour and roughness, then metallic,
        // normal scale, height scale and offset.
        var t = MaterialBlock.TerrainTable;
        Assert.Equal([4, .3f, 1, 15], block[t..(t + 4)]);
        Near([.4f, .5f, 1, .8f], block[(t + 4 + 3 * 8)..(t + 8 + 3 * 8)]);
        Near([1, 1, 2, .3f], block[(t + 8 + 3 * 8)..(t + 12 + 3 * 8)]);
    }

    [Fact]
    public void MissingMapsAndExtraLayersAreLeftOut()
    {
        var material = Terrain(5, normals: false, splat: false);
        material.Terrain!.Layers[1].BaseColor = null;
        var block = Block(material);
        var t = MaterialBlock.TerrainTable;
        // Four layers at most, no splat, layer 1 without a base colour map (mask 1101), no normal maps (scale 0).
        Assert.Equal([4, .3f, 0, 13], block[t..(t + 4)]);
        for (var layer = 0; layer < 4; layer++) Assert.Equal(0, block[t + 8 + layer * 8 + 1]);
        Assert.Equal(0, block[MaterialBlock.SlotTable + 1 * 8 + 7]);
        Assert.Equal(-1, block[MaterialBlock.SlotTable + 12 * 8 + 7]);
        // A material without terrain keeps zero terrain words.
        var plain = Block(new Material { BaseColorTexture = Ref("plain") });
        Assert.All(plain[t..], word => Assert.Equal(0, word));
    }

    [Fact]
    public void DetailLayersAreMarkedBesideTheBaseColourMask()
    {
        var material = Terrain(4);
        material.Terrain!.Layers[1].Detail = true;
        material.Terrain.Layers[3].Detail = true;
        Assert.Equal(15 + 32 + 128, Block(material)[MaterialBlock.TerrainTable + 3]);
    }

    [Fact]
    public void BaseColoursUploadAsSrgbAndNormalsAndTheSplatAsData()
    {
        var material = Terrain(4);
        var scene = new Scene();
        scene.Add(new Node("ground") { Mesh = Geometry.MeshBuilder.ToMesh("ground", Geometry.MeshBuilder.Grid(4, 4, 2, material)) });
        var resources = new GpuResources(scene);
        var terrain = material.Terrain!;
        bool Srgb(TextureReference reference) => resources.Textures.Single(u => ReferenceEquals(u.Texture, reference.Texture)).Srgb;
        Assert.All(terrain.Layers, layer => Assert.True(Srgb(layer.BaseColor!)));
        Assert.All(terrain.Layers, layer => Assert.False(Srgb(layer.Normal!)));
        Assert.False(Srgb(terrain.Splat!));
        Assert.Equal(9, resources.Textures.Count);
    }

    [Fact]
    public void OnlyTerrainMaterialsCompileTheTerrainPath()
    {
        // A terrain reads its splat and normal maps behind its own bits, never the extension slots' lookup (C31).
        Assert.Equal(ShaderFeatures.Terrain | ShaderFeatures.TerrainNormals | ShaderFeatures.TerrainHeight, ShaderFeatureSet.Of(Terrain(4)));
        Assert.Equal(ShaderFeatures.Terrain | ShaderFeatures.TerrainHeight, ShaderFeatureSet.Of(Terrain(1, normals: false, splat: false)));
        Assert.Equal(ShaderFeatures.CoreMapSpecialization | ShaderFeatures.BaseColorMap,
            ShaderFeatureSet.Of(new Material { BaseColorTexture = Ref("plain") }));
        Assert.Contains("const F_TERRAIN = 512u;", WgslShaders.Scene);
        Assert.Contains("if (feature(F_TERRAIN) && m.terrain[0].x > 0.5)", WgslShaders.Scene);
        Assert.Contains("terrain: array<vec4f, 9>", WgslShaders.Scene);
    }

    [Fact]
    public void LayeredChunksNeedFarLessTextureMemoryThanComposedOnes()
    {
        long Textures(Scene scene)
        {
            var resources = new GpuResources(scene);
            return new GpuMemoryEstimator().Estimate(resources, null, 100, 100, 1, 1024, 0).Textures;
        }
        var layered = Textures(TerrainDemo.Create());
        var composed = Textures(TerrainDemo.Create(composed: true));
        output.WriteLine($"4 chunks: layered {layered / 1024.0:0} KiB (8 shared 128-texel layer maps, 4 splats of 32), composed {composed / 1024.0:0} KiB (4 x 512 texels)");
        // Four 512-texel RGBA8 maps with mips are 5.3 MiB; the layered set about 0.7 MiB, and shared by any number of chunks.
        Assert.True(layered * 5 < composed, $"{layered} against {composed}");
    }

    [Fact]
    public void SteadyTerrainFramesAllocateNothing()
    {
        // Every frame packs each material again to find in-place edits: the terrain packing must not allocate either.
        var bytes = FrameAllocationTests.BytesPerFrame(TerrainDemo.Create(), new OrbitCamera { Radius = 40, Beta = 1, Far = 500 },
            new SceneLighting { Environment = null });
        output.WriteLine($"terrain: {bytes} bytes allocated per frame");
        Assert.Equal(0, bytes);
    }

    private static void Near(float[] expected, float[] actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++) Assert.Equal(expected[i], actual[i], 5);
    }
}

using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Viewer;
using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// C31: the terrain quality level. What each level packs, uploads and compiles for a layered terrain material, and how
/// the device class decides it.
/// </summary>
public class TerrainQualityTests(ITestOutputHelper output)
{
    private static TextureReference Ref(string name) => new() { Texture = new Texture { Name = name, Image = Image.FromRgba(4, 4, new byte[64], name) } };

    private static Material Terrain(bool normals = true)
    {
        var terrain = new TerrainLayers { Splat = Ref("splat"), HeightBlend = .3f };
        for (var i = 0; i < 4; i++)
            terrain.Layers.Add(new TerrainLayer { BaseColor = Ref($"albedo{i}"), Normal = normals ? Ref($"normal{i}") : null, Roughness = .2f * (i + 1) });
        return new Material { Name = "ground", Terrain = terrain };
    }

    [Fact]
    public void EachLevelKeepsOnlyItsShaderFeatures()
    {
        var all = ShaderFeatures.Terrain | ShaderFeatures.TerrainNormals | ShaderFeatures.TerrainHeight;
        Assert.Equal(all, ShaderFeatureSet.Of(Terrain(), TerrainQuality.High));
        Assert.Equal(ShaderFeatures.Terrain | ShaderFeatures.TerrainHeight, ShaderFeatureSet.Of(Terrain(), TerrainQuality.Medium));
        Assert.Equal(ShaderFeatures.Terrain, ShaderFeatureSet.Of(Terrain(), TerrainQuality.Low));
        // Layers without normal maps compile no normal blend at any level.
        Assert.Equal(ShaderFeatures.Terrain | ShaderFeatures.TerrainHeight, ShaderFeatureSet.Of(Terrain(normals: false), TerrainQuality.High));
        // The level touches terrain materials only.
        var coated = new Material { ClearcoatFactor = 1, ClearcoatTexture = Ref("coat") };
        Assert.Equal(ShaderFeatures.CoreMapSpecialization | ShaderFeatures.Clearcoat | ShaderFeatures.ExtensionTextures,
            ShaderFeatureSet.Of(coated, TerrainQuality.Low));
    }

    [Fact]
    public void TheSceneModuleGuardsEveryTerrainPart()
    {
        foreach (var module in new[] { WgslShaders.Scene, WgslShaders.SceneWith(4, false), WgslShaders.SceneWith(16, true), WgslShaders.SceneWith(4, true) })
        {
            Assert.Contains("const F_TERRAIN_NORMALS = 1024u;", module);
            Assert.Contains("const F_TERRAIN_HEIGHT = 2048u;", module);
            // The normal maps: core slot 4 and the extension slots of layers 1 to 3; the splat; the blends.
            Assert.Contains("if ((!feature(F_TERRAIN) || feature(F_TERRAIN_NORMALS)) && (allCoreMaps || feature(F_EMISSIVE_MAP)))", module);
            foreach (var slot in new[] { 5, 6, 9 }) Assert.Contains($"extSampleTerrainNormal({slot}u, in.uv)", module);
            Assert.Contains("extSampleTerrainSplat(12u, in.uv)", module);
            Assert.Contains("if (!feature(F_EXTENSION_TEXTURES) && !feature(F_TERRAIN_NORMALS)) { return vec4f(1.0); }", module);
            Assert.Contains("if (!feature(F_EXTENSION_TEXTURES) && !feature(F_TERRAIN)) { return vec4f(1.0); }", module);
            Assert.Contains("if (feature(F_TERRAIN_HEIGHT) && depth > 0.0) {", module);
            Assert.Contains("if (feature(F_TERRAIN_NORMALS)) { n = normalize(tbn * t.normal); }", module);
        }
    }

    [Fact]
    public void BelowHighTheNormalMapsAreNeitherPackedNorUploaded()
    {
        var material = Terrain();
        float[] Block(TerrainQuality quality)
        {
            var block = new float[MaterialBlock.Floats];
            MaterialBlock.Write(material, block, quality);
            return block;
        }
        float Unit(float[] block, int slot) => block[MaterialBlock.SlotTable + slot * 8 + 7];
        float NormalScale(float[] block, int layer) => block[MaterialBlock.TerrainTable + 4 + layer * 8 + 5];
        var (high, medium, low) = (Block(TerrainQuality.High), Block(TerrainQuality.Medium), Block(TerrainQuality.Low));
        // High: normal 0 in core slot 4, normals 1 to 3 in units 0 to 2, the splat in unit 3.
        Assert.Equal([1f, 0, 1, 2, 3], [Unit(high, 4), Unit(high, 5), Unit(high, 6), Unit(high, 9), Unit(high, 12)]);
        // Medium and low: no normal slot, the splat in the first unit, every normal scale 0.
        foreach (var block in new[] { medium, low })
        {
            Assert.Equal([0f, -1, -1, -1, 0], [Unit(block, 4), Unit(block, 5), Unit(block, 6), Unit(block, 9), Unit(block, 12)]);
            for (var layer = 0; layer < 4; layer++) Assert.Equal(0, NormalScale(block, layer));
            // Base colours, layer factors and the splat flag are those of the full material.
            Assert.Equal(high.AsSpan(MaterialBlock.SlotTable, 4 * 8).ToArray(), block.AsSpan(MaterialBlock.SlotTable, 4 * 8).ToArray());
            Assert.Equal(high[MaterialBlock.TerrainTable + 2], block[MaterialBlock.TerrainTable + 2]);
            Assert.Equal(high[MaterialBlock.TerrainTable + 7], block[MaterialBlock.TerrainTable + 7]);
        }
        for (var layer = 0; layer < 4; layer++) Assert.Equal(1, NormalScale(high, layer));
        // The height-blend depth survives medium and is zero at low.
        Assert.Equal([.3f, .3f, 0], [high[MaterialBlock.TerrainTable + 1], medium[MaterialBlock.TerrainTable + 1], low[MaterialBlock.TerrainTable + 1]]);

        int Uploaded(TerrainQuality quality)
        {
            var scene = new Scene();
            scene.Add(new Node("ground") { Mesh = Geometry.MeshBuilder.ToMesh("ground", Geometry.MeshBuilder.Grid(4, 4, 2, material)) });
            return new GpuResources(scene, terrain: quality).Textures.Count;
        }
        Assert.Equal([9, 5, 5], [Uploaded(TerrainQuality.High), Uploaded(TerrainQuality.Medium), Uploaded(TerrainQuality.Low)]);
    }

    [Fact]
    public void MediumHalvesTheLayeredTextureMemory()
    {
        long Textures(TerrainQuality quality, bool composed = false) =>
            new GpuMemoryEstimator().Estimate(new GpuResources(TerrainDemo.Create(composed), terrain: quality), null, 100, 100, 1, 1024, 0).Textures;
        var (high, medium, composed) = (Textures(TerrainQuality.High), Textures(TerrainQuality.Medium), Textures(TerrainQuality.High, composed: true));
        output.WriteLine($"4 chunks: high {high / 1024.0:0} KiB, medium {medium / 1024.0:0} KiB, composed {composed / 1024.0:0} KiB");
        Assert.True(medium < high * .6 && medium * 10 < composed, $"{medium} against {high} and {composed}");
    }

    [Fact]
    public void TheDeviceClassDecidesTheLevel()
    {
        string[] features = [];
        var desktop = RenderQualityDecision.Decide(new WebGpuViewOptions(), "nvidia | geforce", features);
        var mobile = RenderQualityDecision.Decide(new WebGpuViewOptions(), "arm | bifrost", features);
        Assert.Equal(TerrainQuality.High, desktop.TerrainQuality);
        Assert.Equal(TerrainQuality.Medium, mobile.TerrainQuality);
        Assert.DoesNotContain("terrain", desktop.Summary, StringComparison.Ordinal);
        Assert.Contains(", terrain medium", mobile.Summary, StringComparison.Ordinal);
        // Overrides on either class; without a mobile profile the desktop option applies everywhere.
        var options = new WebGpuViewOptions { TerrainQuality = TerrainQuality.Low };
        options.Mobile!.TerrainQuality = TerrainQuality.High;
        Assert.Equal(TerrainQuality.Low, RenderQualityDecision.Decide(options, "nvidia | geforce", features).TerrainQuality);
        Assert.Equal(TerrainQuality.High, RenderQualityDecision.Decide(options, "arm | bifrost", features).TerrainQuality);
        options.Mobile = null;
        Assert.Equal(TerrainQuality.Low, RenderQualityDecision.Decide(options, "arm | bifrost", features).TerrainQuality);
        Assert.Equal(TerrainQuality.High, new NativeRendererOptions().TerrainQuality);
    }

    [Theory]
    [InlineData(TerrainQuality.Medium)]
    [InlineData(TerrainQuality.Low)]
    public void ReducedTerrainFramesAllocateNothing(TerrainQuality quality)
    {
        var scene = TerrainDemo.Create();
        var builder = new FrameBuilder(scene, new GpuResources(scene, terrain: quality));
        var (camera, lighting) = (new OrbitCamera { Radius = 40, Beta = 1, Far = 500 }, new SceneLighting { Environment = null });
        for (var i = 0; i < 8; i++) builder.BuildPacket(camera, 1.5f, lighting);
        var least = long.MaxValue;
        for (var run = 0; run < 3; run++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 16; i++) builder.BuildPacket(camera, 1.5f, lighting);
            least = Math.Min(least, (GC.GetAllocatedBytesForCurrentThread() - before) / 16);
        }
        Assert.Equal(0, least);
    }
}

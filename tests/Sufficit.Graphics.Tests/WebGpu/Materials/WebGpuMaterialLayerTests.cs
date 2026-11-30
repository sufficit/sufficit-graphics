using System.Runtime.InteropServices;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

public class WebGpuMaterialLayerTests
{
    [Fact]
    public void MaterialBlockCarriesTheKhrLayers()
    {
        var material = new Material
        {
            Ior = 1.33f, SpecularFactor = .5f, SpecularColorFactor = new(1, .5f, .25f), ClearcoatFactor = .8f, ClearcoatRoughnessFactor = .2f,
            SheenColorFactor = new(.1f, .2f, .3f), SheenRoughnessFactor = .4f, TransmissionFactor = 1, ThicknessFactor = .3f
        };
        var b = MemoryMarshal.Cast<byte, float>(MaterialBlock.Build(material)).ToArray();
        Assert.Equal(MaterialBlock.Floats, b.Length);
        Assert.Equal([.8f, .2f, 1.33f, .5f], b[32..36]);
        Assert.Equal([1, .5f, .25f, 1], b[36..40]);
        Assert.Equal([.1f, .2f, .3f, .4f], b[40..44]);
        Assert.Equal(.3f, b[30]);
        Assert.Equal(1e30f, b[47]);   // no attenuation distance: no absorption
    }

    [Fact]
    public void MaterialBlockCarriesIridescenceAnisotropyAndDispersion()
    {
        var material = new Material
        {
            IridescenceFactor = .5f, IridescenceIor = 1.4f, IridescenceThicknessMinimum = 120, IridescenceThicknessMaximum = 480,
            AnisotropyStrength = .7f, AnisotropyRotation = MathF.PI / 2, Dispersion = .3f
        };
        var b = MemoryMarshal.Cast<byte, float>(MaterialBlock.Build(material)).ToArray();
        Assert.Equal([.5f, 1.4f, 120, 480], b[48..52]);
        Assert.Equal(.7f, b[20]);
        Assert.Equal(0, b[21], 5);                      // cos of the rotation
        Assert.Equal(1, b[22], 5);                      // sin of the rotation
        Assert.Equal(.3f, b[17]);
    }

    [Fact]
    public void TransmissiveDrawsWaitForTheSceneCopy()
    {
        var scene = new Scene();
        scene.Add(new Node("wall") { Translation = new(0, 0, -2), Mesh = MeshBuilder.ToMesh("w", MeshBuilder.Box(new(4, 4, .2f))) });
        scene.Add(new Node("glass") { Mesh = MeshBuilder.ToMesh("g", MeshBuilder.Sphere(.5f, material: new Material { TransmissionFactor = 1 })) });
        var resources = new GpuResources(scene);
        var p = new PacketReader(new FrameBuilder(scene, resources).Build(new OrbitCamera { Radius = 6 }, 1, new SceneLighting()));
        Assert.Equal(1, p.Header(20));              // the executor splits the pass around a copy of the opaque scene
        Assert.Equal(1, p.Header(14));              // only the wall is opaque
        Assert.Equal(2, p.Header(1));
        Assert.Contains(resources.Pipelines, pipeline => pipeline.Blend);
        Assert.Equal(p.Header(21), p.Header(5));    // the wall casts once per cascade; the glass is not a shadow caster
    }
}

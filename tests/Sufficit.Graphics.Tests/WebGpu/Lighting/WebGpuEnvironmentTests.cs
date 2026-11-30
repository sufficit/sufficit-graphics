using System.Runtime.InteropServices;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

public class WebGpuEnvironmentTests
{
    private const int G = FrameBuilder.HeaderWords;

    [Fact]
    public void UploadedEnvironmentReplacesTheHemisphereAndWritesSH()
    {
        var scene = new Scene();
        scene.Add(new Node { Mesh = MeshBuilder.ToMesh("b", MeshBuilder.Box(Vector3.One)) });
        var lighting = new SceneLighting { EnvironmentIntensity = 1.5f, EnvironmentRotation = .3f, Background = new(.1f, .2f, .3f) };
        lighting.EnvironmentSH = lighting.Environment!.Downsample().Downsample().IrradianceSH9();
        lighting.EnvironmentMipLevels = 6;
        var w = MemoryMarshal.Cast<byte, float>(new FrameBuilder(scene, new GpuResources(scene)).Build(new OrbitCamera(), 1, lighting)).ToArray();
        Assert.Equal(0, w[G + 20]);              // no hemisphere
        Assert.Equal(new Vector3(.1f, .2f, .3f), new Vector3(w[G + 180], w[G + 181], w[G + 182]));
        Assert.Equal(1.5f, w[G + 184]);
        Assert.Equal(5, w[G + 185]);             // last mip index
        Assert.Equal(1, w[G + 186]);
        Assert.Equal(.3f, w[G + 187]);
        Assert.Equal(lighting.EnvironmentSH[0].X, w[G + 188]);
        Assert.Equal(1, w[G + 30]);              // sun still present by default
    }

    [Fact]
    public void FidelityPresetUsesOnlyTheEnvironment()
    {
        var scene = new Scene();
        scene.Add(new Node { Mesh = MeshBuilder.ToMesh("b", MeshBuilder.Box(Vector3.One)) });
        var lighting = new SceneLighting();
        lighting.UseFidelityPreset();
        lighting.EnvironmentSH = new Vector3[9];
        var w = MemoryMarshal.Cast<byte, float>(new FrameBuilder(scene, new GpuResources(scene)).Build(new OrbitCamera(), 1, lighting)).ToArray();
        Assert.Equal(0, w[G + 30]);  // no punctual light
        Assert.Equal(0, w[G + 51]);  // no shadows
        Assert.Equal((float)ToneMapping.AcesGamma22, w[G + 23]); // the harness's own encode
        Assert.Equal(1 / .6f, w[G + 28], 4); // exposure, like Babylon.js's fidelity harness
        Assert.Equal(0, w[G + 180]); // black background
    }

    // M9: diffuse irradiance comes from the roughness-1 prefiltered mip, not SH9 (15% too bright facing the camera in the
    // Render Fidelity lightroom); that mip keeps enough texels and samples to be exact.
    [Fact]
    public void DiffuseUsesTheRoughestPrefilteredMip()
    {
        Assert.True(EnvironmentUpload.SpecularCubeSize >> (EnvironmentUpload.SpecularMipLevels - 1) >= 16);
        var roughness = EnvironmentUpload.Prepare(Assets.EnvironmentMap.Neutral()).Roughness;
        Assert.Equal(1, roughness[^1]);
        Assert.Contains("irradianceIbl(rotateY(n, -g.ibl.w))", WgslShaders.Scene);
        Assert.Contains("textureSampleLevel(specularEnv, envSampler, n, g.ibl.y)", WgslShaders.Scene);
        Assert.Contains("64.0 * env.roughness", WgslShaders.Prefilter);
    }
}

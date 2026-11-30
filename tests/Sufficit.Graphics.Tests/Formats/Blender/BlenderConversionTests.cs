using System.IO.Compression;
using Sufficit.Graphics.Formats.Blender;
using Sufficit.Graphics.Formats.Gltf;

namespace Sufficit.Graphics.Tests;

// Real FBX and USD conversions through Blender. They skip when Blender is not installed (PATH or SUFFICIT_BLENDER) or
// the samples of tests/samples/fetch-samples.sh are missing.
[Trait(TestCategory.Name, TestCategory.Blender)]
[Trait(TestCategory.Name, TestCategory.Samples)]
public class BlenderConversionTests
{
    private static BlenderConverter Converter()
    {
        var converter = BlenderConverter.TryCreate();
        Skip.If(converter is null, $"Blender not found: put blender on the PATH or set {BlenderConverter.EnvironmentVariable}=<path to the blender executable>.");
        return converter!;
    }

    [SkippableFact]
    public void UsdzCesiumManMatchesTheKhronosGltf()
    {
        var usdz = SampleAssets.Require("usd", "CesiumMan.usdz");
        var reference = GltfReader.Load(SampleAssets.Require("khronos", "CesiumMan", "glTF", "CesiumMan.gltf"), new GltfReadOptions { SkipImages = true });
        var scene = Converter().Load(usdz);
        AssertSameModel(reference, scene);
        Assert.Single(scene.Textures);
    }

    [SkippableFact]
    public void UsdcInsideTheUsdzConvertsAlone()
    {
        var usdz = SampleAssets.Require("usd", "CesiumMan.usdz");
        var reference = GltfReader.Load(SampleAssets.Require("khronos", "CesiumMan", "glTF", "CesiumMan.gltf"), new GltfReadOptions { SkipImages = true });
        var converter = Converter();
        var directory = Directory.CreateTempSubdirectory("sufficit-usdc-");
        try
        {
            ZipFile.ExtractToDirectory(usdz, directory.FullName);
            var usdc = Directory.EnumerateFiles(directory.FullName, "*.usdc", SearchOption.AllDirectories).Single();
            AssertSameModel(reference, converter.Load(usdc));
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [SkippableTheory]
    [InlineData("usd", "UtahTeapot.usd", 2472, 0, 0)]
    [InlineData("usd", "BoxAnimated.usdz", 254, 0, 2)]
    [InlineData("fbx", "box.fbx", 12, 0, 0)]
    [InlineData("fbx", "spider.fbx", 1368, 0, 0)]
    [InlineData("fbx", "animation_with_skeleton.fbx", 2112, 16, 1)]
    public void ConvertsSamples(string folder, string file, int triangles, int joints, int clips)
    {
        var path = SampleAssets.Require(folder, file);
        var scene = Converter().Load(path);
        Assert.Equal(triangles, scene.CountTriangles());
        Assert.Equal(joints, scene.Skins.Sum(s => s.Joints.Count));
        Assert.Equal(clips, scene.Animations.Count);
        Assert.False(scene.ComputeBounds().IsEmpty);
    }

    [SkippableFact]
    public void AnimationsCanBeLeftOut()
    {
        var path = SampleAssets.Require("fbx", "animation_with_skeleton.fbx");
        var scene = Converter().Load(path, new BlenderConversionOptions { Animations = false });
        Assert.Empty(scene.Animations);
        Assert.Single(scene.Skins);
    }

    private static void AssertSameModel(Scene reference, Scene scene)
    {
        Assert.Equal(reference.CountTriangles(), scene.CountTriangles());
        Assert.Equal(reference.Skins.Sum(s => s.Joints.Count), scene.Skins.Sum(s => s.Joints.Count));
        Assert.Equal(reference.Animations.Count, scene.Animations.Count);
        var (a, b) = (reference.ComputeBounds(), scene.ComputeBounds());
        Assert.True(Vector3.Distance(a.Min, b.Min) < .01f && Vector3.Distance(a.Max, b.Max) < .01f, $"bounds {a} vs {b}");
    }
}

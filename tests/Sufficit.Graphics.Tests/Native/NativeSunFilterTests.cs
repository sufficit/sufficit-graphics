using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeSunFilterTests(ITestOutputHelper output)
{
    private const string Reference = """
        fn shadowCascade(c: u32, world: vec3f, n: vec3f) -> f32 {
          let q = cascadeCoord(c, world, n);
          if (q.w < 0.5) { return 1.0; }
          var sum = 0.0;
          for (var y = -1; y <= 1; y++) {
            for (var x = -1; x <= 1; x++) {
              sum += textureSampleCompareLevel(shadowMap, shadowSampler, q.xy + vec2f(f32(x), f32(y)) * g.shadowParams.z, i32(c), q.z - g.shadowParams.x);
            }
          }
          return sum / 9.0;
        }

        """;

    // The four weighted taps against the nine they replace; a small map makes every penumbra several pixels wide.
    [SkippableTheory]
    [InlineData(256)]
    [InlineData(1024)]
    public void FourWeightedTapsMatchTheNineTapFilter(int mapSize)
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, ShadowMapSize = mapSize });
        var scene = TestScenes.Forest(25);
        scene.Add(new Node("sun")
        {
            Rotation = Quaternion.CreateFromYawPitchRoll(.45f, -.7f, 0),
            Light = new Light { Kind = LightKind.Directional, Intensity = 4 }
        });
        renderer.Lighting.Shadows = true;
        renderer.Load(scene);
        (renderer.Camera.Radius, renderer.Camera.Beta) = (14, 1.1f);
        var four = renderer.Render(192, 128);

        var module = WgslSources.Get("scene", 1);
        var start = module.IndexOf("fn shadowCascade(", StringComparison.Ordinal);
        Assert.True(start >= 0);
        var end = module.IndexOf("// Point-light cube shadow", start, StringComparison.Ordinal);
        Assert.True(end > start);
        renderer.ReloadShaders(new Dictionary<string, string> { ["scene"] = module[..start] + Reference + module[end..] });
        var nine = renderer.Render(192, 128);
        var difference = four.Compare(nine, threshold: 4);
        output.WriteLine(difference.ToString());
        Assert.True(difference.MeanDifference < .1 && difference.OffShare < .005, difference.ToString());

        // The shadows must be visible, or the comparison would prove nothing.
        renderer.Lighting.Shadows = false;
        Assert.True(nine.Compare(renderer.Render(192, 128)).MeanDifference > .5);
        Assert.Empty(NativeGpu.Problems(renderer));
    }
}

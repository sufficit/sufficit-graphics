using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C18 T11 on the GPU: WGSL replaced at runtime takes effect on the next frame, compiler errors arrive as diagnostics,
// and the built-in sources come back.
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeShaderReloadTests(ITestOutputHelper output)
{
    [SkippableFact]
    public void ReplacedShadersTakeEffectAndErrorsAreReported()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, ShadowMapSize = 256 });
        renderer.Load(TestScenes.Box());
        var before = renderer.Render(64, 64);

        // The output pass painting everything magenta: the original entry point renamed and still called, so the module
        // keeps the bindings the executor sets (its pipeline layout is derived from them).
        var magenta = WgslSources.Get("output", 1).Replace("@fragment fn fsOutput(in: OutVOut) -> @location(0) vec4f {", "fn fsOutputBuiltIn(in: OutVOut) -> vec4f {", StringComparison.Ordinal)
            + "\n@fragment fn fsOutput(in: OutVOut) -> @location(0) vec4f { return vec4f(1.0, 0.0, 1.0, 1.0) + 0.0 * fsOutputBuiltIn(in); }\n";
        renderer.ReloadShaders(new Dictionary<string, string> { ["output"] = magenta });
        var painted = renderer.Render(64, 64);
        var centre = (32 * 64 + 32) * 4;
        foreach (var d in renderer.Diagnostics) output.WriteLine(d.ToString());
        Assert.Empty(renderer.Diagnostics);
        Assert.Equal(new byte[] { 255, 0, 255 }, painted.Rgba[centre..(centre + 3)]);

        // A typo in the scene shader: a ShaderCompilation error naming the module.
        renderer.ReloadShaders(new Dictionary<string, string> { ["scene"] = WgslSources.Get("scene", 1) + "\nfn broken( {\n" });
        try { renderer.Render(64, 64); }
        catch (Exception e) { output.WriteLine($"render with a broken shader: {e.GetType().Name}: {e.Message}"); }
        foreach (var d in renderer.Diagnostics) output.WriteLine(d.ToString());
        var compile = renderer.Diagnostics.First(d => d.Code == WebGpuDiagnosticCode.ShaderCompilation && d.Severity == WebGpuDiagnosticSeverity.Error);
        Assert.Contains("scene", compile.Detail, StringComparison.Ordinal);
        // The line of the typo (appended after the built-in source) and its column.
        var line = WgslSources.Get("scene", 1).Split('\n').Length + 1;
        Assert.Contains($"{line}:12", compile.Message, StringComparison.Ordinal);

        // Back to the built-in sources: the same image as before.
        renderer.ReloadShaders();
        var after = renderer.Render(64, 64);
        Assert.Equal(0, before.Compare(after).MeanDifference, 2);
    }
}

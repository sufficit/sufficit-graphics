namespace Sufficit.Graphics.Tests;

/// <summary>
/// Values of the <c>Category</c> trait. A test without one is a pure unit test: no GPU, no download, no external tool.
/// Tag every test (or its class) that needs something else, so tiers can be selected with
/// <c>dotnet test --filter "Category=Gpu"</c> or excluded with <c>--filter "Category!=Gpu"</c>. See tests/README.md.
/// </summary>
internal static class TestCategory
{
    /// <summary>The trait name.</summary>
    public const string Name = "Category";

    /// <summary>Renders through the native executor and needs a WebGPU adapter (<see cref="NativeGpu"/>).</summary>
    public const string Gpu = "Gpu";

    /// <summary>Reads third-party assets that are downloaded, never committed (<see cref="SampleAssets"/>).</summary>
    public const string Samples = "Samples";

    /// <summary>Runs Blender to convert FBX or USD.</summary>
    public const string Blender = "Blender";

    /// <summary>Measures time; runs in the unit tier with loose ceilings, but can be excluded on a saturated machine.</summary>
    public const string Benchmark = "Benchmark";
}

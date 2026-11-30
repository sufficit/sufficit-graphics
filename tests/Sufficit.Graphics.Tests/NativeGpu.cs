using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// Creates native renderers for GPU tests. Without Dawn or an adapter the test is reported as skipped, unless
/// <c>SUFFICIT_GRAPHICS_REQUIRE_GPU=1</c> (set by the CI jobs that install an adapter), where it fails instead.
/// </summary>
internal static class NativeGpu
{
    internal static bool Required => Environment.GetEnvironmentVariable("SUFFICIT_GRAPHICS_REQUIRE_GPU") == "1";

    internal static NativeRenderer Create(ITestOutputHelper output, NativeRendererOptions? options = null)
    {
        if (NativeRenderer.TryCreate(out var renderer, out var reason, options))
        {
            output.WriteLine(renderer!.Adapter);
            return renderer;
        }
        if (Required) Assert.Fail($"SUFFICIT_GRAPHICS_REQUIRE_GPU=1 but there is no native GPU: {reason}");
        Skip.If(true, $"No native GPU: {reason}");
        throw new InvalidOperationException("Unreachable.");
    }
}

using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// Creates native renderers for GPU tests (trait <see cref="TestCategory.Gpu"/>). Without Dawn or an adapter the test is
/// reported as skipped, unless <c>SUFFICIT_GRAPHICS_REQUIRE_GPU=1</c> (set by the CI jobs that install an adapter), where
/// it fails instead.
/// </summary>
internal static class NativeGpu
{
    /// <summary>The environment variable that turns a missing adapter into a failure.</summary>
    public const string RequireVariable = "SUFFICIT_GRAPHICS_REQUIRE_GPU";

    /// <summary>What to install, shown in the skip reason.</summary>
    internal const string Hint =
        "on Linux install libc++1 and libunwind (or put libc++.so.1, libc++abi.so.1 and libunwind.so.1 on LD_LIBRARY_PATH) " +
        "and a Vulkan driver (mesa-vulkan-drivers gives lavapipe); set " + RequireVariable + "=1 to fail instead of skipping";

    internal static bool Required => Environment.GetEnvironmentVariable(RequireVariable) == "1";

    /// <summary>
    /// Warnings and errors of a renderer, leaving out informational reports such as the load notes of a glTF file
    /// (derived tangents, required extensions), which real assets legitimately produce.
    /// </summary>
    internal static List<Sufficit.Graphics.WebGpu.WebGpuDiagnostic> Problems(NativeRenderer renderer) =>
        renderer.Diagnostics.Where(d => d.Severity != Sufficit.Graphics.WebGpu.WebGpuDiagnosticSeverity.Info).ToList();

    internal static NativeRenderer Create(ITestOutputHelper output, NativeRendererOptions? options = null)
    {
        if (NativeRenderer.TryCreate(out var renderer, out var reason, options))
        {
            output.WriteLine(renderer!.Adapter);
            return renderer;
        }
        if (Required) Assert.Fail($"{RequireVariable}=1 but there is no native GPU: {reason}");
        Skip.If(true, $"No native GPU ({reason}): {Hint}.");
        throw new InvalidOperationException("Unreachable.");
    }
}

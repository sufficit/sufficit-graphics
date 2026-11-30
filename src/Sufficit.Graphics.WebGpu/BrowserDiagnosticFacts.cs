using static Sufficit.Graphics.WebGpu.WebGpuDiagnosticCode;
using static Sufficit.Graphics.WebGpu.WebGpuDiagnosticSeverity;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Turns the raw facts the JavaScript executor reports (a kind and a few values) into diagnostics: C# decides the code,
/// the severity and the wording. Kinds: <c>shader-error</c>, <c>shader-warning</c>, <c>shader-info</c> (message, module
/// in detail, line and column), <c>validation</c>, <c>out-of-memory</c>, <c>internal</c> (uncaptured errors),
/// <c>device-lost</c> (reason in detail), <c>texture</c> (texture id, MIME type in detail), <c>frame</c> and
/// <c>sync-frames</c>. The <c>pipelines</c> fact (a compile time, not a problem) goes to
/// <see cref="WebGpuRenderer.PipelineCompilations"/> instead.
/// </summary>
internal static class BrowserDiagnosticFacts
{
    internal static WebGpuDiagnostic From(string kind, string? message, string? detail, int resource, int line, int column)
    {
        message ??= "";
        var (code, severity, text, id) = kind switch
        {
            "shader-error" or "shader-warning" or "shader-info" => (ShaderCompilation, kind == "shader-error" ? Error : kind == "shader-warning" ? Warning : Info,
                $"WGSL {detail} {kind[7..]} {line}:{column} {message}", (int?)null),
            "validation" => (Validation, Error, $"Validation: {message}", null),
            "out-of-memory" => (OutOfMemory, Error, $"Out of memory: {message}", null),
            "internal" => (Internal, Error, $"Internal: {message}", null),
            "device-lost" => (DeviceLost, Error, $"WebGPU device lost ({detail}): {message}", null),
            "texture" => (TextureDecodeFailed, Warning, $"Texture {resource} ({detail}) could not be created: {message}", resource),
            "frame" => (FrameFailed, Error, $"Frame failed: {message}", null),
            "sync-frames" => (SyncFramesUnavailable, Info, $"Synchronous frames are unavailable, using asynchronous interop: {message}", null),
            _ => (Other, Warning, $"{kind}: {message}", resource >= 0 ? resource : (int?)null),
        };
        return new WebGpuDiagnostic(code, severity, WebGpuDiagnosticSource.Browser, text, detail, id);
    }
}

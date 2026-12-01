using WebGpuSharp;
using static Sufficit.Graphics.WebGpu.WebGpuDiagnosticCode;
using static Sufficit.Graphics.WebGpu.WebGpuDiagnosticSeverity;

namespace Sufficit.Graphics.WebGpu.Native;

/// <summary>
/// The native counterpart of <c>BrowserDiagnosticFacts</c>: Dawn's compilation messages, error scopes, device loss and
/// executor failures as <see cref="WebGpuDiagnostic"/> with the same codes. The message text is what
/// <see cref="NativeRenderer.Messages"/> listed before diagnostics existed.
/// </summary>
internal static class NativeDiagnosticFacts
{
    private const WebGpuDiagnosticSource Native = WebGpuDiagnosticSource.Native;

    internal static WebGpuDiagnostic Shader(string module, CompilationMessageType type, ulong line, ulong column, string message) =>
        new(ShaderCompilation, type switch { CompilationMessageType.Error => Error, CompilationMessageType.Warning => Warning, _ => Info }, Native,
            $"WGSL {module} {type} {line}:{column} {message}", module);

    internal static WebGpuDiagnostic Scope(ErrorType type, string? message) =>
        new(type switch { ErrorType.Validation => Validation, ErrorType.OutOfMemory => OutOfMemory, ErrorType.Internal => Internal, _ => Other },
            Error, Native, $"{type}: {message}");

    internal static WebGpuDiagnostic DeviceLost(string reason, string message) =>
        new(WebGpuDiagnosticCode.DeviceLost, Error, Native, $"Device lost ({reason}): {message}", reason);

    // A KTX2 file without a transcoder has its own code: the fix is a package reference, not a better file.
    internal static WebGpuDiagnostic Texture(int id, string mime, Exception e) =>
        new(mime == "image/ktx2" && e is NotSupportedException ? Ktx2Unavailable : TextureDecodeFailed, Warning, Native,
            $"Texture {id} ({mime}) could not be created: {e.Message}", mime, id);

    internal static WebGpuDiagnostic Frame(Exception e) => new(FrameFailed, Error, Native, $"Frame failed: {e.Message}", e.GetType().Name);

    internal static WebGpuDiagnostic Environment(Exception e) =>
        new(EnvironmentFailed, Error, Native, $"The environment could not be prepared or uploaded: {e.Message}", e.GetType().Name);

    // A capture recorded with the f16 scene module replayed on a device without shader-f16 (or a renderer without HalfPrecision).
    internal static WebGpuDiagnostic ReplayPrecision(string adapter) =>
        new(Other, Warning, Native, $"The capture used the half-precision scene module; {adapter} replays it in full precision "
            + "(create the replaying renderer with HalfPrecision on a device with shader-f16 for the same image).", "shader-f16");
}

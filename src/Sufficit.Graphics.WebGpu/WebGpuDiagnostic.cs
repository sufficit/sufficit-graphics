namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// A structured report from a renderer: WGSL compiler messages, validation and out-of-memory errors, device loss, texture,
/// frame and environment failures. Raised through <see cref="WebGpuRenderer.Diagnostic"/> (and <c>&lt;WebGpuView
/// OnDiagnostic&gt;</c>) in the browser and <c>NativeRenderer.Diagnostic</c> on the desktop, with the same codes.
/// Repeats of the same report (same code, resource and message) are raised once; <see cref="Count"/> keeps the tally in
/// the renderer's <c>Diagnostics</c> list.
/// </summary>
/// <param name="Code">What happened (stable values).</param>
/// <param name="Severity">How serious it is.</param>
/// <param name="Source">Which executor reported it.</param>
/// <param name="Message">Readable text, built in C#.</param>
/// <param name="Detail">Extra context: the shader module, the MIME type, the device-lost reason or the exception type.</param>
/// <param name="ResourceId">The GPU resource id involved (texture id), when there is one.</param>
public sealed record WebGpuDiagnostic(WebGpuDiagnosticCode Code, WebGpuDiagnosticSeverity Severity, WebGpuDiagnosticSource Source, string Message,
    string? Detail = null, int? ResourceId = null)
{
    /// <summary>How many times this report occurred (at least this many: the browser executor forwards repeats at powers of two).</summary>
    public int Count { get; init; } = 1;

    /// <inheritdoc />
    public override string ToString() => Count > 1 ? $"{Severity} {Code}: {Message} (×{Count})" : $"{Severity} {Code}: {Message}";
}

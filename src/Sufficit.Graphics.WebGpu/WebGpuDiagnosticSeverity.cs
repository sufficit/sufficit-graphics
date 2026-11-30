namespace Sufficit.Graphics.WebGpu;

/// <summary>How serious a <see cref="WebGpuDiagnostic"/> is. Values are stable.</summary>
public enum WebGpuDiagnosticSeverity
{
    /// <summary>Informational: the renderer works, possibly slower (for example asynchronous frames only).</summary>
    Info = 0,
    /// <summary>Something is drawn wrong or degraded (a white texture, a WGSL warning).</summary>
    Warning = 1,
    /// <summary>Rendering failed or may be wrong everywhere (validation, lost device, failed frame).</summary>
    Error = 2,
}

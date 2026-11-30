namespace Sufficit.Graphics.WebGpu;

/// <summary>Which executor reported a <see cref="WebGpuDiagnostic"/>. Values are stable.</summary>
public enum WebGpuDiagnosticSource
{
    /// <summary>The JavaScript executor of <see cref="WebGpuRenderer"/> (or the C# side of the browser renderer).</summary>
    Browser = 0,
    /// <summary>The Dawn executor of <c>Sufficit.Graphics.WebGpu.Native</c>.</summary>
    Native = 1,
}

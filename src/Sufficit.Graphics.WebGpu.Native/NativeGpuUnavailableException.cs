namespace Sufficit.Graphics.WebGpu.Native;

/// <summary>The native WebGPU library could not be loaded or offers no adapter on this machine.</summary>
public sealed class NativeGpuUnavailableException : Exception
{
    /// <summary>Creates the exception.</summary>
    public NativeGpuUnavailableException(string message, Exception? inner = null) : base(message, inner) { }
}

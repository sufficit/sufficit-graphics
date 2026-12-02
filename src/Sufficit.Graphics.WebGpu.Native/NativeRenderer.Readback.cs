namespace Sufficit.Graphics.WebGpu.Native;

public sealed partial class NativeRenderer
{
    /// <summary>
    /// Reads pixels of the last frame (<see cref="Render"/> or <see cref="Present"/>): the final image
    /// (<see cref="PixelSource.Output"/>, RGBA8, display-encoded, at the output size; <see cref="Render"/> returns the same
    /// bytes) or the linear HDR scene colour (<see cref="PixelSource.LinearScene"/>, RGBA16F, at the render size). Waits for
    /// the GPU; nothing is copied unless this is called. The browser's <c>WebGpuRenderer.ReadPixelsAsync</c> returns the same
    /// <see cref="FramePixels"/>.
    /// </summary>
    /// <param name="region">The pixels to read (default: the whole image), cut at the image's edges.</param>
    /// <param name="source">Which image to read.</param>
    public FramePixels ReadPixels(PixelRegion region = default, PixelSource source = PixelSource.Output)
    {
        using var activity = WebGpuTelemetry.Source.StartActivity("graphics.readback");
        byte[] bytes = [];
        Scoped(() => bytes = _executor.ReadPixels(region, source == PixelSource.LinearScene));
        return PixelReadback.Unpack(bytes);
    }
}

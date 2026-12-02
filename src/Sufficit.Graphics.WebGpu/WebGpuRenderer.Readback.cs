using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

public sealed partial class WebGpuRenderer
{
    /// <summary>
    /// Reads pixels of the next frame the executor draws: the final image (<see cref="PixelSource.Output"/>, RGBA8, at the
    /// canvas size, after tone mapping) or the linear HDR scene colour (<see cref="PixelSource.LinearScene"/>, RGBA16F, at
    /// the render size). The copy is recorded into that frame's command buffer and mapped when the GPU is done, so it works
    /// where screenshots of the page do not (software WebGPU in headless browsers, a worker's <c>OffscreenCanvas</c>).
    /// Nothing is copied while no readback is pending; the first <see cref="PixelSource.Output"/> request reconfigures the
    /// canvas so that its texture can be copied (it stays so afterwards).
    /// </summary>
    /// <param name="region">The pixels to read (default: the whole image), cut at the image's edges.</param>
    /// <param name="source">Which image to read.</param>
    public async Task<FramePixels> ReadPixelsAsync(PixelRegion region = default, PixelSource source = PixelSource.Output)
    {
        using var activity = WebGpuTelemetry.Source.StartActivity("graphics.readback");
        return PixelReadback.Unpack(await _executor.ReadPixelsAsync(region.X, region.Y, region.Width, region.Height, source == PixelSource.LinearScene));
    }

    /// <summary>
    /// Reads pixels like <see cref="ReadPixelsAsync"/> and lets the browser download them as a PNG file (the
    /// <c>&lt;WebGpuDiagnostics&gt;</c> overlay has a button for it). Needs a page (not a worker host).
    /// </summary>
    public async Task<FramePixels> DownloadPixelsAsync(string fileName = "frame.png", PixelRegion region = default, PixelSource source = PixelSource.Output)
    {
        var pixels = await ReadPixelsAsync(region, source);
        await _executor.DownloadAsync(pixels.EncodePng(), fileName);
        return pixels;
    }

    /// <summary>
    /// For a renderer in a worker: reads pixels like <see cref="ReadPixelsAsync"/> and posts them to the page with
    /// <c>postMessage</c> on <paramref name="target"/> (null: the worker's global scope, which the page receives on its
    /// <c>Worker</c>), as <c>{ sufficitGraphics: "pixels", renderer, tag, width, height, format, data }</c>: <c>format</c>
    /// is <c>rgba8</c> or <c>rgba16float</c> and <c>data</c> a transferred <c>Uint8Array</c> of tightly packed rows from the top.
    /// </summary>
    /// <param name="target">An object with <c>postMessage</c> (a <c>MessagePort</c>), or null for the worker's global scope.</param>
    /// <param name="tag">Echoed in the message, to match replies to requests.</param>
    /// <param name="region">The pixels to read.</param>
    /// <param name="source">Which image to read.</param>
    [SupportedOSPlatform("browser")]
    public async Task<FramePixels> PostPixelsAsync(JSObject? target = null, string? tag = null, PixelRegion region = default, PixelSource source = PixelSource.Output)
    {
        if (_executor is not WorkerExecutorChannel)
            throw new InvalidOperationException("Pixels are posted only by a renderer created on a canvas without a page (CreateAsync(JSObject, ...)); use ReadPixelsAsync.");
        var pixels = await ReadPixelsAsync(region, source);
        WorkerExecutorInterop.PostPixels(target, _id, tag, pixels.Width, pixels.Height, pixels.Format == ImagePixelFormat.Rgba16Float ? "rgba16float" : "rgba8", pixels.Data);
        return pixels;
    }
}

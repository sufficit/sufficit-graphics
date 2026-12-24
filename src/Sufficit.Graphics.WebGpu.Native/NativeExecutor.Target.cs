using WebGpuSharp;
using Buffer = WebGpuSharp.Buffer;

namespace Sufficit.Graphics.WebGpu.Native;

internal sealed partial class NativeExecutor
{
    private RenderTarget? _target;
    // The size of the output (the native stand-in for the canvas), set by Resize.
    private (uint Width, uint Height) _outputSize = (1, 1);

    /// <summary>
    /// Sets the output size to <paramref name="width"/> x <paramref name="height"/>. The targets are allocated by the next
    /// <see cref="Execute"/>: the output at this size, the scene's targets at the packet's render size (header words 43 and 44,
    /// dynamic resolution) or at this size; nothing is reallocated while both stay the same.
    /// </summary>
    internal void Resize(int width, int height) => _outputSize = ((uint)Math.Max(1, width), (uint)Math.Max(1, height));

    internal void ReportRenderScale(AppliedRenderScaleTracker tracker)
    {
        if (_target is not { } target) return;
        var resized = tracker.Current is { } last &&
            (last.CanvasWidth != target.OutputWidth || last.CanvasHeight != target.OutputHeight);
        tracker.Report((int)target.Width, (int)target.Height, (int)target.OutputWidth, (int)target.OutputHeight, 1, resized);
    }

    // Allocates the targets for a scene rendered at w x h into the output size (no-op when neither changed).
    private void RenderTargets(uint w, uint h)
    {
        var (ow, oh) = _outputSize;
        if (_target is { } current && current.Width == w && current.Height == h && current.OutputWidth == ow && current.OutputHeight == oh) return;
        _target?.Destroy();
        // The occlusion target follows the render size; the next occlusion pass allocates it again.
        ReleaseOcclusion();
        ReleaseFog();
        var samples = (uint)_samples;
        // Sampled by the water shader (thickness behind the surface) through a read-only depth attachment.
        var depth = CreateTexture(w, h, 1, _depthFormat, TextureUsage.RenderAttachment | TextureUsage.TextureBinding, samples: samples);
        var (rw, rh) = (Math.Max(1, (w + 1) / 2), Math.Max(1, (h + 1) / 2));
        // Scene renders linear HDR; the output pass tone maps into the output texture.
        _target = new RenderTarget(w, h, ow, oh, depth,
            samples > 1 ? CreateTexture(w, h, 1, Hdr, TextureUsage.RenderAttachment, samples: samples) : null,
            CreateTexture(w, h, 1, Hdr, TextureUsage.RenderAttachment | TextureUsage.TextureBinding | TextureUsage.CopySrc),
            CreateTexture(w, h, 1, Hdr, TextureUsage.TextureBinding | TextureUsage.CopyDst),
            CreateTexture(rw, rh, 1, Hdr, TextureUsage.RenderAttachment | TextureUsage.TextureBinding),
            CreateTexture(rw, rh, 1, _depthFormat, TextureUsage.RenderAttachment),
            CreateTexture(Math.Max(1, w >> 1), Math.Max(1, h >> 1), 1, Hdr, TextureUsage.RenderAttachment | TextureUsage.TextureBinding,
                BloomChain(Math.Max(1, w >> 1), Math.Max(1, h >> 1))),
            CreateTexture(ow, oh, 1, OutputFormat, TextureUsage.RenderAttachment | TextureUsage.CopySrc | TextureUsage.TextureBinding));
        (_bindGroup0, _outputGroup) = (null, null);
    }

    /// <summary>Waits for the GPU and returns the output as tightly packed RGBA8 rows, top row first.</summary>
    internal byte[] ReadOutput() => PixelReadback.Unpack(ReadPixels(default, linear: false)).Data;

    /// <summary>
    /// Copies <paramref name="region"/> of the last frame's output (RGBA8) or of its linear scene target (RGBA16F), waits for
    /// the GPU and returns the bytes in the layout both executors share (<see cref="PixelReadback"/>: header, padded rows).
    /// </summary>
    internal byte[] ReadPixels(PixelRegion region, bool linear)
    {
        var target = _target ?? throw new InvalidOperationException("Nothing was rendered yet.");
        var texture = linear ? target.Hdr : target.Output;
        var (x, y, width, height) = PixelReadback.Clamp(region, (int)texture.GetWidth(), (int)texture.GetHeight());
        var row = PixelReadback.RowBytes(width, linear ? 8 : 4);
        var result = new byte[PixelReadback.HeaderBytes + row * height];
        PixelReadback.WriteHeader(result, width, height, row, linear ? PixelReadback.Rgba16Float : PixelReadback.Rgba8);
        if (width > 0 && height > 0)
        {
            var readback = CreateBuffer((ulong)row * (ulong)height, BufferUsage.CopyDst | BufferUsage.MapRead);
            var encoder = _device.CreateCommandEncoder();
            encoder.CopyTextureToBuffer(new TexelCopyTextureInfo { Texture = texture, Origin = new Origin3D((uint)x, (uint)y, 0) },
                new TexelCopyBufferInfo { Buffer = readback, Layout = new TexelCopyBufferLayout { BytesPerRow = (uint)row, RowsPerImage = (uint)height } },
                new Extent3D((uint)width, (uint)height, 1));
            _queue.Submit(encoder.Finish());
            readback.MapSync(MapMode.Read);
            readback.GetConstMappedRange<byte>(0, (nuint)(row * height), data => data.CopyTo(result.AsSpan(PixelReadback.HeaderBytes)));
            readback.Unmap();
            readback.Destroy();
        }
        ReleaseFrameBuffers();
        return result;
    }

    // Per-pass uniform buffers of the last frames are released once the GPU is done with them.
    private void ReleaseFrameBuffers()
    {
        _queue.OnSubmittedWorkSync();
        foreach (Buffer buffer in _frameBuffers) buffer.Destroy();
        _frameBuffers.Clear();
    }
}

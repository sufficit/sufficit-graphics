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

    // Allocates the targets for a scene rendered at w x h into the output size (no-op when neither changed).
    private void RenderTargets(uint w, uint h)
    {
        var (ow, oh) = _outputSize;
        if (_target is { } current && current.Width == w && current.Height == h && current.OutputWidth == ow && current.OutputHeight == oh) return;
        _target?.Destroy();
        // The occlusion target follows the render size; the next occlusion pass allocates it again.
        ReleaseOcclusion();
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
    internal byte[] ReadOutput()
    {
        var target = _target ?? throw new InvalidOperationException("Nothing was rendered yet.");
        var (width, height) = (target.OutputWidth, target.OutputHeight);
        // Texture-to-buffer copies need rows aligned to 256 bytes.
        var stride = (width * 4 + 255) & ~255u;
        var readback = CreateBuffer((ulong)stride * height, BufferUsage.CopyDst | BufferUsage.MapRead);
        var encoder = _device.CreateCommandEncoder();
        encoder.CopyTextureToBuffer(new TexelCopyTextureInfo { Texture = target.Output },
            new TexelCopyBufferInfo { Buffer = readback, Layout = new TexelCopyBufferLayout { BytesPerRow = stride, RowsPerImage = height } },
            new Extent3D(width, height, 1));
        _queue.Submit(encoder.Finish());
        readback.MapSync(MapMode.Read);
        var pixels = new byte[width * height * 4];
        readback.GetConstMappedRange<byte>(0, (nuint)(stride * height), data =>
        {
            for (var y = 0; y < height; y++) data.Slice((int)(y * stride), (int)width * 4).CopyTo(pixels.AsSpan((int)(y * width * 4)));
        });
        readback.Unmap();
        readback.Destroy();
        ReleaseFrameBuffers();
        return pixels;
    }

    // Per-pass uniform buffers of the last frames are released once the GPU is done with them.
    private void ReleaseFrameBuffers()
    {
        _queue.OnSubmittedWorkSync();
        foreach (Buffer buffer in _frameBuffers) buffer.Destroy();
        _frameBuffers.Clear();
    }
}

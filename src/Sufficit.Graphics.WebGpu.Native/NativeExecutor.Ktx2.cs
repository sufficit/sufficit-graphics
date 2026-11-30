using WebGpuSharp;

namespace Sufficit.Graphics.WebGpu.Native;

internal sealed partial class NativeExecutor
{
    private CompressedTextureFormat[]? _compressed;

    /// <summary>KTX2 transcoder (from <see cref="NativeRendererOptions.Ktx2Transcoder"/>); without one KTX2 textures are drawn white.</summary>
    internal IKtx2Transcoder? Ktx2Transcoder { get; set; }

    // Port of createKtx2Texture (sufficit-graphics-webgpu-ktx2.js): transcodes to the first format of the C# table that the
    // device has, or to RGBA8, and uploads every level. Uncompressed files with a single level get their mips on the GPU.
    private Texture CreateKtx2(ReadOnlySpan<byte> data, bool srgb)
    {
        var transcoder = Ktx2Transcoder ?? throw new NotSupportedException(
            "KTX2 needs a transcoder: reference Sufficit.Graphics.WebGpu.Native.Ktx2 and call NativeRendererOptions.UseKtx2()");
        _compressed ??= [.. CompressedTextureFormat.Preferred.Where(f => _device.HasFeature(GpuEnums.FeatureOf(f.Feature)))];
        var targets = new int[_compressed.Length];
        for (var i = 0; i < targets.Length; i++) targets[i] = _compressed[i].Basis;
        Ktx2Image image;
        using (WebGpuTelemetry.Source.StartActivity("graphics.ktx2.transcode")) image = transcoder.Transcode(data, targets);
        var chosen = image.Target >= 0 ? _compressed[image.Target] : null;
        var format = chosen is null ? srgb ? TextureFormat.RGBA8UnormSrgb : TextureFormat.RGBA8Unorm : GpuEnums.CompressedFormatOf(chosen.Format, srgb);
        var (width, height, levels) = ((uint)image.Width, (uint)image.Height, (uint)image.Levels.Count);
        var generate = chosen is null && levels == 1;
        var count = generate ? (uint)Math.Floor(Math.Log2(Math.Max(width, height))) + 1 : levels;
        var texture = CreateTexture(width, height, 1, format, TextureUsage.TextureBinding | TextureUsage.CopyDst | (generate ? TextureUsage.RenderAttachment : 0), count);
        for (var level = 0; level < levels; level++)
        {
            var (w, h) = (Math.Max(1, width >> level), Math.Max(1, height >> level));
            // Compressed levels are copied in whole blocks: the physical size rounds up to the block size.
            var (blocksX, blocksY) = ((w + 3) / 4, (h + 3) / 4);
            var layout = chosen is null
                ? new TexelCopyBufferLayout { BytesPerRow = w * 4, RowsPerImage = h }
                : new TexelCopyBufferLayout { BytesPerRow = blocksX * (uint)chosen.BlockBytes, RowsPerImage = blocksY };
            var size = chosen is null ? new Extent3D(w, h, 1) : new Extent3D(blocksX * 4, blocksY * 4, 1);
            _queue.WriteTexture(new TexelCopyTextureInfo { Texture = texture, MipLevel = (uint)level }, image.Levels[level], layout, size);
        }
        if (generate) Mipmaps(texture, format, count);
        return texture;
    }
}

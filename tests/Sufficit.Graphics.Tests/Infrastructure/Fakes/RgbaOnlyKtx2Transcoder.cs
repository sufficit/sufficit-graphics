using Sufficit.Graphics.WebGpu.Native;

namespace Sufficit.Graphics.Tests;

/// <summary>Hides the block formats from a transcoder, so KTX2 goes through the executor's RGBA8 path (a device without them).</summary>
internal sealed class RgbaOnlyKtx2Transcoder(IKtx2Transcoder inner) : IKtx2Transcoder
{
    public Ktx2Image Transcode(ReadOnlySpan<byte> data, ReadOnlySpan<int> targets) => inner.Transcode(data, []);
}

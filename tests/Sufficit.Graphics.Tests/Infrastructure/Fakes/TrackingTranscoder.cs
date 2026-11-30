using Sufficit.Graphics.WebGpu.Native;

namespace Sufficit.Graphics.Tests;

/// <summary>A KTX2 transcoder that only counts how many times it was disposed.</summary>
internal sealed class TrackingTranscoder : IKtx2Transcoder, IDisposable
{
    public int DisposeCount { get; private set; }

    public Ktx2Image Transcode(ReadOnlySpan<byte> data, ReadOnlySpan<int> targets) => throw new NotSupportedException();

    public void Dispose() => DisposeCount++;
}

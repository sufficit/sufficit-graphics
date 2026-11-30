using Sufficit.Graphics.WebGpu.Native;
using Sufficit.Graphics.WebGpu.Native.Ktx2;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// Who disposes the KTX2 transcoder: a renderer disposes the one it created from
/// <see cref="NativeRendererOptions.Ktx2TranscoderFactory"/> (what <c>UseKtx2()</c> sets), never one the caller passed in
/// <see cref="NativeRendererOptions.Ktx2Transcoder"/>. Needs an adapter; skipped without one (see NativeGpu).
/// </summary>
[Collection(GpuCollection.Name)]
public class NativeKtx2OwnershipTests(ITestOutputHelper output)
{
    [Fact]
    public void UseKtx2SetsAFactoryNotASharedInstance()
    {
        var options = new NativeRendererOptions().UseKtx2();
        Assert.Null(options.Ktx2Transcoder);
        Assert.NotNull(options.Ktx2TranscoderFactory);
        // A transcoder the caller already chose is left alone.
        using var mine = new BasisKtx2Transcoder();
        var chosen = new NativeRendererOptions { Ktx2Transcoder = mine }.UseKtx2();
        Assert.Same(mine, chosen.Ktx2Transcoder);
    }

    [Trait(TestCategory.Name, TestCategory.Gpu)]
    [SkippableFact]
    public void RendererDisposesOnlyTheTranscoderItCreated()
    {
        var created = new List<TrackingTranscoder>();
        var options = new NativeRendererOptions { SampleCount = 1, Ktx2TranscoderFactory = () => { var t = new TrackingTranscoder(); created.Add(t); return t; } };
        // Two renderers from the same options get one transcoder each, and each disposes only its own.
        var first = NativeGpu.Create(output, options);
        using (var second = NativeGpu.Create(output, options))
        {
            Assert.Equal(2, created.Count);
            first.Dispose();
            first.Dispose(); // idempotent
            Assert.Equal(1, created[0].DisposeCount);
            Assert.Equal(0, created[1].DisposeCount);
        }
        Assert.Equal(1, created[1].DisposeCount);

        var shared = new TrackingTranscoder();
        using (NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, Ktx2Transcoder = shared }.UseKtx2())) { }
        Assert.Equal(0, shared.DisposeCount);
    }
}

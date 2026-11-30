using Sufficit.Graphics.WebGpu.Native;
using WebGpuSharp;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C13c5: presenting into a window. CI has no window, so a BGRA8 texture stands in for the surface texture; the present
// pass must reproduce the offscreen output pixel for pixel. Skipped when there is no adapter (see NativeGpu).
[Collection(GpuCollection.Name)]
public class NativePresentTests(ITestOutputHelper output)
{
    [Trait(TestCategory.Name, TestCategory.Gpu)]
    [SkippableFact]
    public void PresentPassCopiesTheOutputIntoABgraSurface()
    {
        using var renderer = NativeGpu.Create(output);
        renderer.Load(TestScenes.Box());
        const int width = 72, height = 40;
        var expected = renderer.Render(width, height);
        var device = renderer.Device;
        var surface = device.CreateTexture(new TextureDescriptor
        {
            Size = new Extent3D(width, height, 1), Format = TextureFormat.BGRA8Unorm, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySrc,
            MipLevelCount = 1, SampleCount = 1, Dimension = TextureDimension.D2
        });
        renderer.Executor.Present(surface.CreateView(), TextureFormat.BGRA8Unorm);
        var bgra = ReadBack(device, surface, width, height);
        Assert.Empty(renderer.Messages);
        for (var i = 0; i < width * height * 4; i += 4)
        {
            Assert.Equal(expected.Rgba[i], bgra[i + 2]);
            Assert.Equal(expected.Rgba[i + 1], bgra[i + 1]);
            Assert.Equal(expected.Rgba[i + 2], bgra[i]);
            Assert.Equal(255, bgra[i + 3]);
        }
        surface.Destroy();
    }

    [Trait(TestCategory.Name, TestCategory.Gpu)]
    [SkippableFact]
    public void PresentNeedsAWindow()
    {
        using var renderer = NativeGpu.Create(output);
        renderer.Load(TestScenes.Box());
        Assert.Throws<InvalidOperationException>(() => renderer.Present(32, 32));
    }

    [Fact]
    public void WindowHandlesKeepTheirPlatformPointers()
    {
        var xlib = NativeWindowHandle.FromXlib(0x1234, 0x5600001);
        Assert.Equal((NativeWindowSystem.Xlib, (nint)0x1234, (nint)0x5600001), (xlib.System, xlib.Display, xlib.Window));
        Assert.Equal(NativeWindowSystem.MetalLayer, NativeWindowHandle.FromMetalLayer(42).System);
        Assert.Equal((nint)7, NativeWindowHandle.FromWin32(3, 7).Window);
        Assert.Equal((nint)9, NativeWindowHandle.FromWayland(8, 9).Window);
    }

    private static byte[] ReadBack(Device device, Texture texture, int width, int height)
    {
        var stride = ((uint)width * 4 + 255) & ~255u;
        var buffer = device.CreateBuffer(new BufferDescriptor { Size = stride * (ulong)height, Usage = BufferUsage.CopyDst | BufferUsage.MapRead });
        var encoder = device.CreateCommandEncoder();
        encoder.CopyTextureToBuffer(new TexelCopyTextureInfo { Texture = texture },
            new TexelCopyBufferInfo { Buffer = buffer, Layout = new TexelCopyBufferLayout { BytesPerRow = stride, RowsPerImage = (uint)height } },
            new Extent3D((uint)width, (uint)height, 1));
        device.GetQueue().Submit(encoder.Finish());
        buffer.MapSync(MapMode.Read);
        var pixels = new byte[width * height * 4];
        buffer.GetConstMappedRange<byte>(0, (nuint)(stride * height), data =>
        {
            for (var y = 0; y < height; y++) data.Slice((int)(y * stride), width * 4).CopyTo(pixels.AsSpan(y * width * 4));
        });
        buffer.Unmap();
        buffer.Destroy();
        return pixels;
    }
}

using WebGpuSharp;

namespace Sufficit.Graphics.WebGpu.Native;

internal sealed partial class NativeExecutor
{
    private sealed record GpuTexture(Texture Texture, TextureView View, Sampler Sampler);
}

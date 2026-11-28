using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class GpuResources
{
    internal sealed record TextureUpload(Texture Texture, bool Srgb);
}

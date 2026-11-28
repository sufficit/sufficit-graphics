namespace Sufficit.Graphics.WebGpu;

internal sealed partial class GpuResources
{
    internal sealed record MaterialUpload(byte[] Uniform, int[] Textures);
}

using Buffer = WebGpuSharp.Buffer;

namespace Sufficit.Graphics.WebGpu.Native;

internal sealed partial class NativeExecutor
{
    private sealed record GpuMesh(Buffer[] Vertex, Buffer Index, uint IndexCount);
}

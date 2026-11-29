namespace Sufficit.Graphics.WebGpu;

internal sealed partial class GpuResources
{
    internal sealed record PipelineKey(bool Blend, bool Cull, string Topology, bool Mask = false);
}

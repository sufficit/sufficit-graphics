namespace Sufficit.Graphics.WebGpu;

internal sealed partial class GpuResources
{
    /// <summary>One scene pipeline: render state and the material's shader features (<see cref="ShaderFeatureSet.Of"/>).</summary>
    internal sealed record PipelineKey(bool Blend, bool Cull, string Topology, bool Mask = false, ShaderFeatures Features = ShaderFeatures.None);
}

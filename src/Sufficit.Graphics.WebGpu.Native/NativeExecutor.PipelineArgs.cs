namespace Sufficit.Graphics.WebGpu.Native;

internal sealed partial class NativeExecutor
{
    // The arguments of one scene pipeline (createPipeline), kept to compile it for every variant of the scene's features.
    // Compared by reference: a pipeline created again replaces its arguments and makes older compilations stale.
    private sealed class PipelineArgs(bool blend, bool cull, string topology, bool mask, string? label, bool overdraw, uint features)
    {
        internal bool Blend { get; } = blend;
        internal bool Cull { get; } = cull;
        internal string Topology { get; } = topology;
        internal bool Mask { get; } = mask;
        internal string? Label { get; } = label;
        internal bool Overdraw { get; } = overdraw;
        internal uint Features { get; } = features;
    }
}

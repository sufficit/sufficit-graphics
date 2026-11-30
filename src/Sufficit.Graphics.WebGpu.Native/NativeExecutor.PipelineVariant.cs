using WebGpuSharp;

namespace Sufficit.Graphics.WebGpu.Native;

internal sealed partial class NativeExecutor
{
    // The scene pipelines of one value of the scene's shader features: a table indexed by pipeline id, and the
    // asynchronous compilations still running for it.
    private sealed class PipelineVariant(uint features)
    {
        internal uint Features { get; } = features;
        internal List<RenderPipeline?> Table { get; } = [];
        internal List<(int Id, PipelineArgs Args, Task<RenderPipeline> Task)> Pending { get; } = [];
        internal long Started { get; set; }
        internal long Used { get; set; }
    }
}

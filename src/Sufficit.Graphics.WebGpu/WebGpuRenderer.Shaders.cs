using Microsoft.JSInterop;

namespace Sufficit.Graphics.WebGpu;

public sealed partial class WebGpuRenderer
{
    /// <summary>
    /// Development aid: replaces the WGSL modules the executor compiles (by <see cref="WgslSources.Names"/>; modules left out
    /// use the built-in source, and null restores every built-in one) and rebuilds the executor on the same device, then
    /// uploads every resource again on the next frame, as after a lost device. Compiler messages arrive as
    /// <see cref="WebGpuDiagnosticCode.ShaderCompilation"/> diagnostics with the module, line and column. Edit files from
    /// <see cref="WgslSources.Export"/>; the viewer's <c>shaders=&lt;url&gt;</c> polls such a directory and calls this.
    /// </summary>
    /// <exception cref="ArgumentException">A name that is not a module.</exception>
    public async Task ReloadShadersAsync(IReadOnlyDictionary<string, string>? sources = null)
    {
        var shaders = WgslSources.Resolve(sources, _options.SampleCount, _options.HalfPrecision, _options.LocalShadowTaps, _options.FogSteps);
        await _executor.ReloadShadersAsync(shaders);
        // A new executor: resources from the first id, the environment and every object slot on the next frame.
        (_uploaded, _uploadedEnvironment, _appliedEnvironment) = (default, null, null);
    }
}

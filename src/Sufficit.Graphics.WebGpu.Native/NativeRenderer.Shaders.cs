namespace Sufficit.Graphics.WebGpu.Native;

public sealed partial class NativeRenderer
{
    // The WGSL overrides in use (every module by name), or null for the built-in sources.
    private IReadOnlyDictionary<string, string>? _shaders;

    /// <summary>
    /// Development aid: replaces the WGSL modules the executor compiles (by <see cref="WgslSources.Names"/>; modules left out
    /// use the built-in source, and null restores every built-in one), recreates the executor on the same device and
    /// uploads every resource again, as after a lost device. Compiler messages arrive as
    /// <see cref="WebGpuDiagnosticCode.ShaderCompilation"/> diagnostics naming the module, line and column. Pair it with
    /// <see cref="WgslSources.Export"/> and a file watcher (the desktop sample's <c>--shaders</c>), or the CLI's
    /// <c>render --shaders</c>.
    /// </summary>
    /// <exception cref="ArgumentException">A name that is not a module.</exception>
    public void ReloadShaders(IReadOnlyDictionary<string, string>? sources = null)
    {
        _shaders = sources is null || sources.Count == 0 ? null : WgslSources.Resolve(sources, _options.SampleCount);
        var transcoder = _executor.Ktx2Transcoder;
        _executor.Dispose();
        _executor = CreateExecutor(transcoder);
        // Everything again: resources from the first id, the environment and every object slot on the next frame.
        (_configured, _uploaded, _uploadedEnvironment, _environmentUploaded) = (default, default, null, false);
        if (_resources is { } resources) Scoped(() => UploadPending(resources));
    }
}

namespace Sufficit.Graphics.WebGpu.Native;

public sealed partial class NativeRenderer
{
    // Explicit overrides only, so recovery and replay can select the other built-in modules for their own options.
    private IReadOnlyDictionary<string, string>? _shaders;

    /// <summary>The scene shader shades colour and BRDF terms in half precision (<see cref="NativeRendererOptions.HalfPrecision"/> and the device has <c>shader-f16</c>).</summary>
    public bool HalfPrecision { get; private set; }

    /// <summary>Large instance sets are culled on the GPU (<see cref="NativeRendererOptions.GpuCulling"/> and the device has <c>indirect-first-instance</c>).</summary>
    public bool GpuCulling { get; private set; }

    /// <summary>The quality in use: device class, MSAA, shadow map size and what automatic ambient occlusion means (see <see cref="RenderQuality"/>).</summary>
    public RenderQuality Quality => RenderQualityDecision.Native(Adapter, _options.SampleCount, _options.ShadowMapSize, HalfPrecision, GpuCulling)
        with { FogSteps = _fogSteps, FogScale = _fogScale, LocalShadowTaps = WgslShaders.LocalShadowTaps(_options.LocalShadowTaps), TerrainQuality = _options.TerrainQuality, SkyQuality = _options.SkyQuality,
            ShadowCascadeInterval = Math.Clamp(_options.ShadowCascadeInterval, 1, CascadeShadows.MaxInterval),
            ShadowLightStep = Math.Max(0, _options.ShadowLightStep), DynamicShadowDistance = Math.Max(0, _options.DynamicShadowDistance) };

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
        var shaders = WgslSources.Resolve(sources, _options.SampleCount, HalfPrecision, _options.LocalShadowTaps, _fogSteps);
        _shaders = sources is { Count: > 0 } ? new Dictionary<string, string>(sources, StringComparer.Ordinal) : null;
        var transcoder = _executor.Ktx2Transcoder;
        _executor.Dispose();
        _executor = CreateExecutor(transcoder, shaders);
        // Everything again: resources from the first id, the environment and every object slot on the next frame.
        (_configured, _uploaded, _uploadedEnvironment, _environmentUploaded) = (default, default, null, false);
        if (_resources is { } resources) Scoped(() => UploadPending(resources));
    }
}

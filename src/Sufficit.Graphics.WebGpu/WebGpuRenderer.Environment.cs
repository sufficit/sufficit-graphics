using Microsoft.JSInterop;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

public sealed partial class WebGpuRenderer
{
    private EnvironmentMap? _uploadedEnvironment, _appliedEnvironment;
    private long _environmentBytes = GpuMemoryEstimator.NoEnvironmentBytes;

    /// <summary>
    /// True once <see cref="SceneLighting.Environment"/> (or the map generated from <see cref="SceneLighting.Sky"/>) is uploaded and its irradiance is in use (or IBL is off).
    /// Captures and tests wait for it: decoding and prefiltering a large HDR can take several frames.
    /// </summary>
    public bool EnvironmentReady => ReferenceEquals(Lighting.CurrentEnvironment, _appliedEnvironment);

    /// <summary>
    /// Replaces the image-based lighting. C# prepares the equirectangular data, the SH9 irradiance and the BRDF LUT;
    /// the GPU projects it to a cube and prefilters the specular mips with C#-provided WGSL. Null disables IBL.
    /// </summary>
    /// <remarks>A failure is reported as <see cref="WebGpuDiagnosticCode.EnvironmentFailed"/> and rethrown; the previous lighting stays.</remarks>
    public async Task SetEnvironmentAsync(EnvironmentMap? environment)
    {
        Lighting.Environment = environment;
        await UploadReportedAsync(Lighting.CurrentEnvironment);
    }

    // Uploads the environment the frame needs (a sky's generated map while SceneLighting.Sky is set); failures are reported.
    private async Task UploadReportedAsync(EnvironmentMap? environment)
    {
        try { await UploadEnvironmentAsync(environment); }
        catch (Exception e) when (e is not JSDisconnectedException and not OperationCanceledException)
        {
            Report(new WebGpuDiagnostic(WebGpuDiagnosticCode.EnvironmentFailed, WebGpuDiagnosticSeverity.Error, WebGpuDiagnosticSource.Browser,
                $"The environment could not be prepared or uploaded: {e.Message}", e.GetType().Name));
            throw;
        }
    }

    // The frame loop and LoadAsync apply the current environment (SceneLighting.Environment or the sky's) without throwing: a
    // failure is already reported, and the environment is not retried until it changes again.
    private async Task ApplyEnvironmentAsync()
    {
        try { await UploadReportedAsync(Lighting.CurrentEnvironment); }
        catch (Exception e) when (e is not JSDisconnectedException and not OperationCanceledException) { }
    }

    private async Task UploadEnvironmentAsync(EnvironmentMap? environment)
    {
        _uploadedEnvironment = environment;
        if (environment is null)
        {
            Lighting.EnvironmentSH = null;
            _appliedEnvironment = null;
            _recorder?.ClearEnvironment();
            await _executor.ClearEnvironmentAsync();
            return;
        }
        var upload = EnvironmentUpload.Prepare(environment);
        _environmentBytes = GpuMemoryEstimator.EnvironmentBytes(upload);
        _recorder?.Environment(upload);
        await _executor.CreateEnvironmentAsync(upload.Width, upload.Height, upload.Equirect,
            upload.BaseSize, upload.SpecularSize, upload.Roughness, upload.Samples, upload.LutSize, upload.Lut);
        // A newer environment may have been requested while this one uploaded; its SH must win.
        if (!ReferenceEquals(_uploadedEnvironment, environment)) return;
        Lighting.EnvironmentSH = upload.Irradiance;
        _appliedEnvironment = environment;
        Lighting.EnvironmentMipLevels = upload.Roughness.Length;
    }
}

using Microsoft.JSInterop;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

public sealed partial class WebGpuRenderer
{
    private EnvironmentMap? _uploadedEnvironment, _appliedEnvironment;

    /// <summary>
    /// True once <see cref="SceneLighting.Environment"/> is uploaded and its irradiance is in use (or IBL is off).
    /// Captures and tests wait for it: decoding and prefiltering a large HDR can take several frames.
    /// </summary>
    public bool EnvironmentReady => ReferenceEquals(Lighting.Environment, _appliedEnvironment);

    /// <summary>
    /// Replaces the image-based lighting. C# prepares the equirectangular data, the SH9 irradiance and the BRDF LUT;
    /// the GPU projects it to a cube and prefilters the specular mips with C#-provided WGSL. Null disables IBL.
    /// </summary>
    public async Task SetEnvironmentAsync(EnvironmentMap? environment)
    {
        Lighting.Environment = environment;
        _uploadedEnvironment = environment;
        if (environment is null)
        {
            Lighting.EnvironmentSH = null;
            _appliedEnvironment = null;
            await _handle.InvokeVoidAsync("clearEnvironment");
            return;
        }
        var upload = EnvironmentUpload.Prepare(environment);
        await _handle.InvokeVoidAsync("createEnvironment", upload.Width, upload.Height, upload.Equirect,
            upload.BaseSize, upload.SpecularSize, upload.Roughness, upload.Samples, upload.LutSize, upload.Lut);
        // A newer environment may have been requested while this one uploaded; its SH must win.
        if (!ReferenceEquals(_uploadedEnvironment, environment)) return;
        Lighting.EnvironmentSH = upload.Irradiance;
        _appliedEnvironment = environment;
        Lighting.EnvironmentMipLevels = upload.Roughness.Length;
    }
}

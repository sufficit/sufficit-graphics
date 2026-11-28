namespace Sufficit.Graphics.Babylon;

/// <summary>Options for <see cref="BabylonRenderer"/>.</summary>
public sealed class BabylonViewOptions
{
    /// <summary>Antialiasing on the default framebuffer.</summary>
    public bool Antialias { get; set; } = true;
    /// <summary>Prefer WebGPU when the browser supports it (falls back to WebGL2).</summary>
    public bool PreferWebGpu { get; set; }
    /// <summary>Clear colour as linear RGBA.</summary>
    public float[] ClearColor { get; set; } = [.06f, .07f, .09f, 1];
    /// <summary>Add a hemispheric and a directional light when the scene has no lights.</summary>
    public bool DefaultLights { get; set; } = true;
    /// <summary>Optional prefiltered environment (.env) for image-based lighting.</summary>
    public string? EnvironmentTextureUrl { get; set; }
    /// <summary>Use a built-in orbit camera instead of the scene's first camera.</summary>
    public bool OrbitCamera { get; set; } = true;
    /// <summary>Show a ground grid under the content.</summary>
    public bool Ground { get; set; } = true;
    /// <summary>Preserve the drawing buffer so screenshots and pixel tests can read it.</summary>
    public bool PreserveDrawingBuffer { get; set; }
}

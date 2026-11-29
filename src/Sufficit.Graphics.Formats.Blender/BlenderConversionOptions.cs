namespace Sufficit.Graphics.Formats.Blender;

/// <summary>Options for <see cref="BlenderConverter"/>.</summary>
public sealed class BlenderConversionOptions
{
    /// <summary>Export animation clips (skeletal, object and baked USD transform animation). Default true.</summary>
    public bool Animations { get; set; } = true;

    /// <summary>Time allowed for Blender before it is killed. Default five minutes.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(5);
}

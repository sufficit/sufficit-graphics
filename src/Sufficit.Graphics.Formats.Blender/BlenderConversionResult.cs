namespace Sufficit.Graphics.Formats.Blender;

/// <summary>Outcome of a successful conversion.</summary>
public sealed class BlenderConversionResult
{
    internal BlenderConversionResult(string output, string summary, TimeSpan duration, string log)
    {
        Output = output;
        Summary = summary;
        Duration = duration;
        Log = log;
    }

    /// <summary>Path of the written GLB.</summary>
    public string Output { get; }

    /// <summary>JSON printed by the conversion script: Blender version and the imported objects, meshes, armatures, actions and materials.</summary>
    public string Summary { get; }

    /// <summary>Wall-clock time of the Blender run.</summary>
    public TimeSpan Duration { get; }

    /// <summary>Blender's standard output and error.</summary>
    public string Log { get; }
}

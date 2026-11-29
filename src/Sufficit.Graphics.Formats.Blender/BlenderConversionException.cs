namespace Sufficit.Graphics.Formats.Blender;

/// <summary>Raised when Blender is missing, fails, times out or writes no GLB.</summary>
public sealed class BlenderConversionException : Exception
{
    /// <summary>Creates the exception.</summary>
    public BlenderConversionException(string message, string? log = null, int? exitCode = null) : base(message)
    {
        Log = log;
        ExitCode = exitCode;
    }

    /// <summary>Blender's output, when it ran.</summary>
    public string? Log { get; }

    /// <summary>Blender's exit code, when it exited.</summary>
    public int? ExitCode { get; }
}

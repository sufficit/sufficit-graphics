using System.Diagnostics;
using System.Text;
using Sufficit.Graphics.Formats.Gltf;

namespace Sufficit.Graphics.Formats.Blender;

/// <summary>
/// Converts FBX and USD files to GLB by running Blender in background mode with an embedded import/export script, so
/// that formats without a managed reader reach the same <see cref="Scene"/> model through glTF. Blender is found through
/// <see cref="EnvironmentVariable"/>, the <c>PATH</c> or the usual install folders.
/// </summary>
public sealed partial class BlenderConverter
{
    /// <summary>Environment variable with the path of the Blender executable; it wins over the <c>PATH</c>.</summary>
    public const string EnvironmentVariable = "SUFFICIT_BLENDER";

    private const string ResultMarker = "SUFFICIT_RESULT ", ErrorMarker = "SUFFICIT_ERROR ";

    /// <summary>Uses the given Blender executable.</summary>
    public BlenderConverter(string executable)
    {
        ArgumentException.ThrowIfNullOrEmpty(executable);
        Executable = executable;
    }

    /// <summary>Path of the Blender executable.</summary>
    public string Executable { get; }

    /// <summary>Input extensions the converter accepts.</summary>
    public static IReadOnlyList<string> InputExtensions { get; } = [".fbx", ".usd", ".usda", ".usdc", ".usdz"];

    /// <summary>True when the file extension is FBX or USD.</summary>
    public static bool Supports(string path) => InputExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>A converter for the Blender found by <see cref="FindExecutable"/>, or null when there is none.</summary>
    public static BlenderConverter? TryCreate() => FindExecutable() is { } executable ? new BlenderConverter(executable) : null;

    /// <summary>A converter for the Blender found by <see cref="FindExecutable"/>.</summary>
    /// <exception cref="BlenderConversionException">Blender was not found.</exception>
    public static BlenderConverter Create() => TryCreate() ?? throw new BlenderConversionException(
        $"Blender was not found. Install Blender 4.2 or later (https://www.blender.org/download/) and put 'blender' on the PATH, " +
        $"or set {EnvironmentVariable} to its executable.");

    /// <summary>Command-line arguments of a conversion run.</summary>
    public static IReadOnlyList<string> BuildArguments(string script, string input, string output, BlenderConversionOptions? options = null)
    {
        List<string> arguments = ["--background", "--factory-startup", "--python-exit-code", "3", "--python", script, "--", input, output];
        if (options is { Animations: false }) arguments.Add("--no-animations");
        return arguments;
    }

    /// <summary>Converts <paramref name="input"/> (FBX or USD) to the GLB file <paramref name="output"/>.</summary>
    /// <exception cref="BlenderConversionException">Blender failed, timed out or wrote no GLB.</exception>
    public BlenderConversionResult Convert(string input, string output, BlenderConversionOptions? options = null)
    {
        options ??= new BlenderConversionOptions();
        input = Path.GetFullPath(input);
        output = Path.GetFullPath(output);
        if (!Supports(input)) throw new BlenderConversionException($"'{Path.GetExtension(input)}' is not an FBX or USD file.");
        if (!File.Exists(input)) throw new FileNotFoundException("Input file not found.", input);
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        if (File.Exists(output)) File.Delete(output);

        var script = Path.Combine(Path.GetTempPath(), $"sufficit-graphics-convert-{Environment.ProcessId}-{Guid.NewGuid():N}.py");
        try
        {
            File.WriteAllText(script, Script());
            var (exitCode, log, duration) = Run(BuildArguments(script, input, output, options), options.Timeout);
            var lines = log.Split('\n');
            var error = lines.FirstOrDefault(l => l.StartsWith(ErrorMarker, StringComparison.Ordinal))?[ErrorMarker.Length..].Trim();
            if (exitCode != 0 || !File.Exists(output))
                throw new BlenderConversionException(
                    $"Blender could not convert {Path.GetFileName(input)} (exit code {exitCode}): {error ?? LastLines(log, 8)}", log, exitCode);
            var summary = lines.FirstOrDefault(l => l.StartsWith(ResultMarker, StringComparison.Ordinal))?[ResultMarker.Length..].Trim() ?? "{}";
            return new BlenderConversionResult(output, summary, duration, log);
        }
        finally
        {
            File.Delete(script);
        }
    }

    /// <summary>Converts <paramref name="input"/> to a temporary GLB and reads it into a scene.</summary>
    public Scene Load(string input, BlenderConversionOptions? options = null, GltfReadOptions? readOptions = null)
    {
        var directory = Directory.CreateTempSubdirectory("sufficit-graphics-");
        try
        {
            var result = Convert(input, Path.Combine(directory.FullName, Path.GetFileNameWithoutExtension(input) + ".glb"), options);
            var scene = GltfReader.Load(result.Output, readOptions);
            scene.Name ??= Path.GetFileNameWithoutExtension(input);
            return scene;
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>The embedded Blender Python script.</summary>
    public static string Script()
    {
        using var stream = typeof(BlenderConverter).Assembly.GetManifestResourceStream("Sufficit.Graphics.Formats.Blender.convert.py")!;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private (int ExitCode, string Log, TimeSpan Duration) Run(IReadOnlyList<string> arguments, TimeSpan timeout)
    {
        var start = new ProcessStartInfo(Executable)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        var log = new StringBuilder();
        var clock = Stopwatch.StartNew();
        using var process = new Process { StartInfo = start };
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) lock (log) log.AppendLine(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) lock (log) log.AppendLine(e.Data); };
        try
        {
            process.Start();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            throw new BlenderConversionException($"Blender could not be started from '{Executable}': {e.Message}");
        }
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        if (!process.WaitForExit(timeout))
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
            throw new BlenderConversionException($"Blender did not finish within {timeout.TotalSeconds:0} s.", log.ToString());
        }
        process.WaitForExit(); // Flushes the asynchronous output readers.
        lock (log) return (process.ExitCode, log.ToString(), clock.Elapsed);
    }

    private static string LastLines(string text, int count) =>
        string.Join(" | ", text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).TakeLast(count));
}

namespace Sufficit.Graphics.Formats.Blender;

public sealed partial class BlenderConverter
{
    /// <summary>
    /// Finds Blender: <see cref="EnvironmentVariable"/>, then <c>blender</c> on the <c>PATH</c>, then the default install
    /// folders on macOS and Windows (newest version first). Returns null when none exists.
    /// </summary>
    public static string? FindExecutable() => Locate(Environment.GetEnvironmentVariable(EnvironmentVariable), Environment.GetEnvironmentVariable("PATH"));

    internal static string? Locate(string? configured, string? path)
    {
        if (!string.IsNullOrWhiteSpace(configured)) return File.Exists(configured) ? Path.GetFullPath(configured) : null;
        var names = OperatingSystem.IsWindows() ? new[] { "blender.exe" } : ["blender"];
        foreach (var directory in (path ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            foreach (var name in names)
            {
                var candidate = Path.Combine(directory, name);
                if (File.Exists(candidate)) return candidate;
            }
        return DefaultLocations().FirstOrDefault(File.Exists);
    }

    private static IEnumerable<string> DefaultLocations()
    {
        if (OperatingSystem.IsMacOS())
        {
            yield return "/Applications/Blender.app/Contents/MacOS/Blender";
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Applications/Blender.app/Contents/MacOS/Blender");
        }
        else if (OperatingSystem.IsWindows())
        {
            foreach (var root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) })
            {
                var foundation = Path.Combine(root, "Blender Foundation");
                if (!Directory.Exists(foundation)) continue;
                foreach (var install in Directory.EnumerateDirectories(foundation, "Blender*").OrderByDescending(VersionOf))
                    yield return Path.Combine(install, "blender.exe");
            }
        }
        else
        {
            yield return "/snap/bin/blender";
            yield return "/var/lib/flatpak/exports/bin/org.blender.Blender";
        }
    }

    private static Version VersionOf(string directory) =>
        Version.TryParse(Path.GetFileName(directory).Replace("Blender", "", StringComparison.OrdinalIgnoreCase).Trim(), out var v) ? v : new Version();
}

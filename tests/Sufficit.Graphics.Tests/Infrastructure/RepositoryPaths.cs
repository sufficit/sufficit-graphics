namespace Sufficit.Graphics.Tests;

/// <summary>
/// Paths inside the repository checkout, found by walking up from the test binaries to <c>Sufficit.Graphics.slnx</c>.
/// The one place that knows the layout of <c>tests/</c>.
/// </summary>
internal static class RepositoryPaths
{
    private static readonly Lazy<string> RootPath = new(() =>
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Sufficit.Graphics.slnx"))) return dir.FullName;
        throw new InvalidOperationException($"Repository root (Sufficit.Graphics.slnx) not found above {AppContext.BaseDirectory}.");
    });

    /// <summary>The repository root.</summary>
    public static string Root => RootPath.Value;

    /// <summary>A path below the repository root.</summary>
    public static string Combine(params string[] parts) => Path.Combine([Root, .. parts]);

    /// <summary>Committed test fixtures: <c>tests/Sufficit.Graphics.Tests/fixtures/&lt;parts&gt;</c>.</summary>
    public static string Fixtures(params string[] parts) => Combine(["tests", "Sufficit.Graphics.Tests", "fixtures", .. parts]);

    /// <summary>Committed sample metadata (reference digests, generator scripts): <c>tests/samples/&lt;parts&gt;</c>.</summary>
    public static string Samples(params string[] parts) => Combine(["tests", "samples", .. parts]);

    /// <summary>Visual regression goldens captured in Chrome: <c>tests/visual/goldens/&lt;parts&gt;</c>.</summary>
    public static string VisualGoldens(params string[] parts) => Combine(["tests", "visual", "goldens", .. parts]);
}

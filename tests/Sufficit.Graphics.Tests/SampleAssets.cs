namespace Sufficit.Graphics.Tests;

/// <summary>
/// Third-party samples downloaded by <c>tests/samples/fetch-samples.sh</c> (never committed). Tests that need them skip
/// when they are absent. <c>SUFFICIT_GRAPHICS_SAMPLES</c> overrides the default <c>tests/samples/downloads</c>.
/// </summary>
internal static class SampleAssets
{
    public static string Root
    {
        get
        {
            if (Environment.GetEnvironmentVariable("SUFFICIT_GRAPHICS_SAMPLES") is { Length: > 0 } custom) return custom;
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "Sufficit.Graphics.slnx"))) return Path.Combine(dir.FullName, "tests", "samples", "downloads");
            return Path.Combine(AppContext.BaseDirectory, "samples");
        }
    }

    /// <summary>Path of a sample file, skipping the test when it has not been downloaded.</summary>
    public static string Require(params string[] parts)
    {
        var path = Path.Combine([Root, .. parts]);
        Skip.IfNot(File.Exists(path), $"Sample {path} is missing; run tests/samples/fetch-samples.sh.");
        return path;
    }
}

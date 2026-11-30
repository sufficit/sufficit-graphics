namespace Sufficit.Graphics.Tests;

/// <summary>
/// Third-party assets that tests download, never commit. Tests that need them carry the
/// <see cref="TestCategory.Samples"/> trait and skip, naming the script to run, when the file is absent.
/// <list type="bullet">
/// <item><see cref="Require"/>: files from <c>tests/samples/fetch-samples.sh</c>, in <c>tests/samples/downloads</c>
/// or <c>SUFFICIT_GRAPHICS_SAMPLES</c>.</item>
/// <item><see cref="RequireModel"/>: viewer models from <c>tests/visual/fetch-models.sh &lt;dir&gt;</c>, found through
/// <c>SUFFICIT_GRAPHICS_MODELS=&lt;dir&gt;/models</c>.</item>
/// </list>
/// </summary>
internal static class SampleAssets
{
    /// <summary>The environment variable that overrides <see cref="Root"/>.</summary>
    public const string SamplesVariable = "SUFFICIT_GRAPHICS_SAMPLES";

    /// <summary>The environment variable naming the directory of viewer models.</summary>
    public const string ModelsVariable = "SUFFICIT_GRAPHICS_MODELS";

    /// <summary>Where <c>fetch-samples.sh</c> wrote the samples.</summary>
    public static string Root => Environment.GetEnvironmentVariable(SamplesVariable) is { Length: > 0 } custom
        ? custom
        : RepositoryPaths.Samples("downloads");

    /// <summary>Path of a sample file, skipping the test when it has not been downloaded.</summary>
    public static string Require(params string[] parts)
    {
        var path = Path.Combine([Root, .. parts]);
        Skip.IfNot(File.Exists(path),
            $"Sample {path} is missing: run tests/samples/fetch-samples.sh [dir] (and set {SamplesVariable}=<dir> for a custom dir).");
        return path;
    }

    /// <summary>Path of a viewer model (for example <c>DamagedHelmet.glb</c>), skipping the test when it is absent.</summary>
    public static string RequireModel(string file)
    {
        var directory = Environment.GetEnvironmentVariable(ModelsVariable);
        var path = string.IsNullOrEmpty(directory) ? null : Path.Combine(directory, file);
        Skip.If(path is null || !File.Exists(path),
            $"Model {file} is missing: run tests/visual/fetch-models.sh <dir> and set {ModelsVariable}=<dir>/models.");
        return path!;
    }
}

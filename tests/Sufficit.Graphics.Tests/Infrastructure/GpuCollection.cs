namespace Sufficit.Graphics.Tests;

/// <summary>
/// The test classes that create native renderers run one at a time: several Dawn devices created concurrently crashed
/// the test host on WARP (Windows runners).
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public class GpuCollection
{
    /// <summary>The collection name for <c>[Collection(GpuCollection.Name)]</c>.</summary>
    public const string Name = "Gpu";
}

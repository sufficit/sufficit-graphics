namespace Sufficit.Graphics.Tests;

/// <summary>
/// Test classes that measure process-wide memory (<c>GC.GetTotalMemory</c>) run alone: tests of other classes allocating
/// in parallel made "held" figures cross over (a failure in CI, 2026-11-30).
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public class MemoryCollection
{
    /// <summary>The collection name for <c>[Collection(MemoryCollection.Name)]</c>.</summary>
    public const string Name = "Memory";
}

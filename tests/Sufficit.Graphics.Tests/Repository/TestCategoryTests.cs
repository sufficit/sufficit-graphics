using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// Keeps the test tiers honest: a test that reaches <see cref="NativeGpu"/>, <see cref="SampleAssets"/> or Blender,
/// directly or through a helper of its own class, must carry the matching <see cref="TestCategory"/> trait (on the
/// method or the class), so <c>--filter "Category!=Gpu"</c> and friends select what they claim. Classes with GPU tests
/// also join <see cref="GpuCollection"/>, which runs them one at a time.
/// </summary>
public class TestCategoryTests
{
    private static readonly (string Call, string Category)[] Requirements =
    [
        ("NativeGpu.Create", TestCategory.Gpu),
        ("SampleAssets.Require", TestCategory.Samples),
        ("SampleAssets.RequireModel", TestCategory.Samples),
        ("BlenderConverter.TryCreate", TestCategory.Blender),
    ];

    private static readonly string[] TestAttributes = ["Fact", "Theory", "SkippableFact", "SkippableTheory"];

    public static IEnumerable<object[]> TestFiles() =>
        Directory.EnumerateFiles(RepositoryPaths.Combine("tests", "Sufficit.Graphics.Tests"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj"))
            .Select(f => new object[] { Path.GetRelativePath(RepositoryPaths.Root, f) });

    [Theory]
    [MemberData(nameof(TestFiles))]
    public void TestsThatNeedTheEnvironmentCarryTheirCategory(string relativePath)
    {
        var root = CSharpSyntaxTree.ParseText(File.ReadAllText(RepositoryPaths.Combine(relativePath))).GetRoot();
        var missing = new List<string>();
        foreach (var type in root.DescendantNodes().OfType<ClassDeclarationSyntax>())
        {
            var methods = type.Members.OfType<MethodDeclarationSyntax>().GroupBy(m => m.Identifier.Text)
                .ToDictionary(g => g.Key, g => g.ToList());
            var classCategories = Categories(type.AttributeLists);
            var inGpuCollection = type.AttributeLists.SelectMany(l => l.Attributes)
                .Any(a => a.Name.ToString() == "Collection" && a.ArgumentList?.Arguments.FirstOrDefault()?.ToString() == "GpuCollection.Name");
            foreach (var test in type.Members.OfType<MethodDeclarationSyntax>().Where(IsTest))
            {
                var categories = classCategories.Concat(Categories(test.AttributeLists)).ToHashSet();
                var calls = ReachableCalls(test, methods);
                foreach (var (call, category) in Requirements)
                    if (calls.Contains(call) && !categories.Contains(category))
                        missing.Add($"{type.Identifier.Text}.{test.Identifier.Text} calls {call} without [Trait(TestCategory.Name, TestCategory.{category})]");
                if (calls.Contains("NativeGpu.Create") && !inGpuCollection)
                    missing.Add($"{type.Identifier.Text}.{test.Identifier.Text} creates a native renderer outside [Collection(GpuCollection.Name)]");
            }
        }
        Assert.True(missing.Count == 0, string.Join(Environment.NewLine, missing));
    }

    private static bool IsTest(MethodDeclarationSyntax method) =>
        method.AttributeLists.SelectMany(l => l.Attributes).Any(a => TestAttributes.Contains(a.Name.ToString()));

    private static IEnumerable<string> Categories(SyntaxList<AttributeListSyntax> lists) =>
        lists.SelectMany(l => l.Attributes)
            .Where(a => a.Name.ToString() == "Trait" && a.ArgumentList?.Arguments.Count == 2)
            .Select(a => a.ArgumentList!.Arguments[1].Expression.ToString().Replace("TestCategory.", "").Trim('"'));

    // Invoked member names (Type.Member or Member) reachable from a test through the methods of its own class.
    private static HashSet<string> ReachableCalls(MethodDeclarationSyntax test, Dictionary<string, List<MethodDeclarationSyntax>> methods)
    {
        var calls = new HashSet<string>();
        var visited = new HashSet<string>();
        var pending = new Stack<MethodDeclarationSyntax>([test]);
        while (pending.Count > 0)
        {
            foreach (var invocation in pending.Pop().DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                var name = invocation.Expression switch
                {
                    MemberAccessExpressionSyntax member => member.ToString(),
                    IdentifierNameSyntax identifier => identifier.Identifier.Text,
                    _ => null,
                };
                if (name is null || !calls.Add(name)) continue;
                if (methods.TryGetValue(name, out var local) && visited.Add(name))
                    foreach (var method in local) pending.Push(method);
            }
        }
        return calls;
    }
}

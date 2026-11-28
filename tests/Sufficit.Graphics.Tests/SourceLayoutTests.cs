using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sufficit.Graphics.Tests;

// Repository rule: one class or record class per C# file (nested ones go to partial files) and at most 400 lines.
public class SourceLayoutTests
{
    private const int MaxLines = 400;

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Sufficit.Graphics.slnx"))) return dir.FullName;
        throw new InvalidOperationException("Repository root not found.");
    }

    public static IEnumerable<object[]> SourceFiles()
    {
        var root = RepositoryRoot();
        return Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj"))
            .Select(f => new object[] { Path.GetRelativePath(root, f) });
    }

    [Theory]
    [MemberData(nameof(SourceFiles))]
    public void FileHasAtMostOneClassAndFitsTheLineLimit(string relativePath)
    {
        var path = Path.Combine(RepositoryRoot(), relativePath);
        var text = File.ReadAllText(path);
        var lines = File.ReadAllLines(path).Length;
        Assert.True(lines <= MaxLines, $"{relativePath} has {lines} lines; the limit is {MaxLines}.");

        var tree = CSharpSyntaxTree.ParseText(text);
        var classes = tree.GetRoot().DescendantNodes().Where(n => n is ClassDeclarationSyntax ||
            n is RecordDeclarationSyntax r && !r.ClassOrStructKeyword.IsKind(SyntaxKind.StructKeyword)).Cast<TypeDeclarationSyntax>().ToList();
        // A partial file may restate its outer partial class to host one nested class.
        var declared = classes.Where(c => !(c.Modifiers.Any(SyntaxKind.PartialKeyword) && c.Members.OfType<TypeDeclarationSyntax>().Any())).ToList();
        Assert.True(declared.Count <= 1,
            $"{relativePath} declares {declared.Count} classes/records: {string.Join(", ", declared.Select(c => c.Identifier.Text))}.");
    }
}

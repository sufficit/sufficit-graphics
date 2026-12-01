using System.Globalization;
using System.Text.RegularExpressions;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

// WGSL is only compiled in the browser; catch reserved words used as identifiers before that.
public partial class WgslSourceTests
{
    // WGSL reserved words (https://www.w3.org/TR/WGSL/#reserved-words).
    private static readonly HashSet<string> Reserved =
    [
        "NULL", "Self", "abstract", "active", "alignas", "alignof", "as", "asm", "asm_fragment", "async", "attribute", "auto",
        "await", "become", "binding_array", "cast", "catch", "class", "co_await", "co_return", "co_yield", "coherent",
        "column_major", "common", "compile", "compile_fragment", "concept", "const_cast", "consteval", "constexpr", "constinit",
        "crate", "debugger", "decltype", "delete", "demote", "demote_to_helper", "do", "dynamic_cast", "enum", "explicit",
        "export", "extends", "extern", "external", "fallthrough", "filter", "final", "finally", "friend", "from", "fxgroup",
        "get", "goto", "groupshared", "highp", "impl", "implements", "import", "inline", "instanceof", "interface", "layout",
        "lowp", "macro", "macro_rules", "match", "mediump", "meta", "mod", "module", "move", "mut", "mutable", "namespace", "new",
        "nil", "noexcept", "noinline", "nointerpolation", "noperspective", "null", "nullptr", "of", "operator", "package",
        "packoffset", "partition", "pass", "patch", "pixelfragment", "precise", "precision", "premerge", "priv", "protected",
        "pub", "public", "readonly", "ref", "regardless", "register", "reinterpret_cast", "require", "resource", "restrict",
        "self", "set", "shared", "sizeof", "smooth", "snorm", "static", "static_assert", "static_cast", "std", "subroutine",
        "super", "target", "template", "this", "thread_local", "throw", "trait", "try", "type", "typedef", "typeid", "typename",
        "typeof", "union", "unless", "unorm", "unsafe", "unsized", "use", "using", "varying", "virtual", "volatile", "wgsl",
        "where", "with", "writeonly", "yield",
    ];

    public static TheoryData<string> Shaders => new() { "scene", "scene-f16", "scene-4", "scene-f16-4", "water", "water-ms", "rain", "output", "output-ms", "equirect", "prefilter", "mipmap", "bloom", "occlusion", "occlusion-ms", "present", "cull" };

    private static string Source(string name) => name switch
    {
        "scene" => WgslShaders.Scene,
        "scene-f16" => WgslShaders.SceneHalf,
        "scene-4" => WgslShaders.SceneWith(4, false),
        "scene-f16-4" => WgslShaders.SceneWith(4, true),
        "water" => WgslShaders.Water(false),
        "water-ms" => WgslShaders.Water(true),
        "rain" => WgslShaders.Rain,
        "output" => WgslShaders.Output(false),
        "output-ms" => WgslShaders.Output(true),
        "equirect" => WgslShaders.Equirect,
        "prefilter" => WgslShaders.Prefilter,
        "bloom" => WgslShaders.Bloom,
        "occlusion" => WgslShaders.OcclusionPass(false),
        "occlusion-ms" => WgslShaders.OcclusionPass(true),
        "present" => Sufficit.Graphics.WebGpu.Native.NativeExecutor.PresentWgsl,
        "cull" => WgslShaders.Cull,
        _ => WgslShaders.Mipmap
    };

    [Theory]
    [MemberData(nameof(Shaders))]
    public void NoReservedWordIsUsedAsAnIdentifier(string shader)
    {
        var source = Source(shader);
        var declared = Declarations().Matches(source).Select(m => m.Groups["name"].Value)
            .Concat(Parameters().Matches(source).Select(m => m.Groups["name"].Value));
        var clashes = declared.Where(Reserved.Contains).Distinct().ToArray();
        Assert.True(clashes.Length == 0, $"{shader} uses reserved WGSL words: {string.Join(", ", clashes)}");
        // Balanced braces catch most splicing mistakes between C# fragments.
        Assert.Equal(source.Count(c => c == '{'), source.Count(c => c == '}'));
    }

    [Theory]
    [MemberData(nameof(Shaders))]
    public void NoTemplatePlaceholderIsLeft(string shader)
    {
        // Templates use $NAME$ markers; "$" is not a WGSL character, so a marker that was not replaced (a newline-sensitive
        // match on a Windows CRLF checkout, 2026-11-30) fails every pipeline. Catch it on any OS.
        var source = Source(shader);
        var index = source.IndexOf('$');
        Assert.True(index < 0, $"{shader} keeps a template marker: ...{source[Math.Max(0, index - 40)..Math.Min(source.Length, index + 40)]}...");
    }

    [Theory]
    [MemberData(nameof(Shaders))]
    public void SmoothstepEdgesAreIncreasing(string shader)
    {
        // WGSL rejects constant edges with low >= high (Chrome reports it as a shader error); use 1 - smoothstep(a, b, x).
        var reversed = ConstantSmoothstep().Matches(Source(shader))
            .Where(m => double.Parse(m.Groups["low"].Value, CultureInfo.InvariantCulture) >= double.Parse(m.Groups["high"].Value, CultureInfo.InvariantCulture))
            .Select(m => m.Value).ToArray();
        Assert.True(reversed.Length == 0, $"{shader} has reversed smoothstep edges: {string.Join(", ", reversed)}");
    }

    [GeneratedRegex(@"smoothstep\(\s*(?<low>-?\d+(?:\.\d+)?)\s*,\s*(?<high>-?\d+(?:\.\d+)?)\s*,")]
    private static partial Regex ConstantSmoothstep();

    [GeneratedRegex(@"\b(?:let|var|const|fn)\s+(?<name>[A-Za-z_]\w*)")]
    private static partial Regex Declarations();

    [GeneratedRegex(@"[(,]\s*(?<name>[A-Za-z_]\w*)\s*:\s*[A-Za-z_]")]
    private static partial Regex Parameters();
}

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// The WGSL modules both renderers compile, by name, for shader development: read a built-in source, export them to a
/// directory, edit the files and hand them back to <see cref="WebGpuRenderer.ReloadShadersAsync"/> or
/// <c>NativeRenderer.ReloadShaders</c> without restarting. Names: <c>scene</c> (vertex, PBR fragment, shadows), <c>output</c>
/// (tone mapping, fog, SSAO upsampling, bloom composite), <c>mipmap</c>, <c>equirect</c> and <c>prefilter</c> (environment),
/// <c>water</c>, <c>rain</c>, <c>bloom</c>, <c>occlusion</c> (the ambient occlusion pass) and <c>cull</c> (the GPU culling
/// compute pass of large instance sets). A development aid: overrides replace C#'s sources as they are, so they must
/// keep the bindings and entry points the executors use.
/// </summary>
public static class WgslSources
{
    /// <summary>The module names, in the order the executors create them.</summary>
    public static IReadOnlyList<string> Names { get; } = ["scene", "mipmap", "output", "equirect", "prefilter", "water", "rain", "bloom", "occlusion", "cull"];

    /// <summary>The file extension of exported modules, <c>.wgsl</c>.</summary>
    public const string FileExtension = ".wgsl";

    /// <summary>The built-in source of module <paramref name="name"/> for a renderer with <paramref name="sampleCount"/> samples.</summary>
    /// <exception cref="ArgumentException">Not one of <see cref="Names"/>.</exception>
    public static string Get(string name, int sampleCount = 4) => Get(name, sampleCount, halfPrecision: false);

    /// <summary>
    /// The built-in source of module <paramref name="name"/>; with <paramref name="halfPrecision"/> the scene module is its
    /// half-precision variant (<c>enable f16</c>, compiled only on devices with <c>shader-f16</c>; see
    /// <see cref="WebGpuViewOptions.HalfPrecision"/>). Other modules are the same either way.
    /// </summary>
    /// <exception cref="ArgumentException">Not one of <see cref="Names"/>.</exception>
    public static string Get(string name, int sampleCount, bool halfPrecision) => Get(name, sampleCount, halfPrecision, 16);

    /// <summary>
    /// The built-in source of module <paramref name="name"/>, with a scene module whose spot and point-light shadow lookups
    /// take <paramref name="localShadowTaps"/> filter taps (16 or 4; see <see cref="MobileQuality.LocalShadowTaps"/>).
    /// </summary>
    /// <exception cref="ArgumentException">Not one of <see cref="Names"/>.</exception>
    public static string Get(string name, int sampleCount, bool halfPrecision, int localShadowTaps) =>
        Get(name, sampleCount, halfPrecision, localShadowTaps, 32);

    /// <summary>The built-in module with the selected sample count, scene precision, local-shadow filter and fog ray step count.</summary>
    public static string Get(string name, int sampleCount, bool halfPrecision, int localShadowTaps, int fogSteps) => name switch
    {
        "scene" => WgslShaders.SceneWith(localShadowTaps, halfPrecision),
        "mipmap" => WgslShaders.Mipmap,
        "output" => WgslShaders.Output(sampleCount > 1, fogSteps),
        "equirect" => WgslShaders.Equirect,
        "prefilter" => WgslShaders.Prefilter,
        "water" => WgslShaders.Water(sampleCount > 1),
        "rain" => WgslShaders.Rain,
        "bloom" => WgslShaders.Bloom,
        "occlusion" => WgslShaders.OcclusionPass(sampleCount > 1),
        "cull" => WgslShaders.Cull,
        _ => throw new ArgumentException($"Unknown WGSL module '{name}'; the names are {string.Join(", ", Names)}.", nameof(name))
    };

    /// <summary>
    /// Writes every built-in module to <paramref name="directory"/> as <c>&lt;name&gt;.wgsl</c> (created if needed), keeping
    /// files that already exist unless <paramref name="overwrite"/>. Returns the paths written.
    /// </summary>
    public static IReadOnlyList<string> Export(string directory, int sampleCount = 4, bool overwrite = false)
    {
        Directory.CreateDirectory(directory);
        var written = new List<string>();
        foreach (var name in Names)
        {
            var path = Path.Combine(directory, name + FileExtension);
            if (!overwrite && File.Exists(path)) continue;
            File.WriteAllText(path, Get(name, sampleCount));
            written.Add(path);
        }
        return written;
    }

    /// <summary>The modules present in <paramref name="directory"/> as <c>&lt;name&gt;.wgsl</c>, by name (other files are ignored).</summary>
    public static IReadOnlyDictionary<string, string> Read(string directory)
    {
        var sources = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in Names)
        {
            var path = Path.Combine(directory, name + FileExtension);
            if (File.Exists(path)) sources[name] = File.ReadAllText(path);
        }
        return sources;
    }

    /// <summary>Every module: the overrides where given, the built-in source otherwise.</summary>
    internal static Dictionary<string, string> Resolve(IReadOnlyDictionary<string, string>? overrides, int sampleCount, bool halfPrecision = false,
        int localShadowTaps = 16, int fogSteps = 32)
    {
        if (overrides is not null)
            foreach (var name in overrides.Keys)
                if (!Names.Contains(name)) throw new ArgumentException($"Unknown WGSL module '{name}'; the names are {string.Join(", ", Names)}.", nameof(overrides));
        var sources = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in Names) sources[name] = overrides?.GetValueOrDefault(name) ?? Get(name, sampleCount, halfPrecision, localShadowTaps, fogSteps);
        return sources;
    }
}

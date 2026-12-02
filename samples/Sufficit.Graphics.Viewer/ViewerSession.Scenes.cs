using System.Diagnostics;
using Sufficit.Graphics.Formats.Gltf;
using Sufficit.Graphics.Formats.Gltf.Draco;
using Sufficit.Graphics.Formats.Obj;

namespace Sufficit.Graphics.Viewer;

internal sealed partial class ViewerSession
{
    /// <summary>
    /// Builds the scene the query asks for: <c>demo=</c>, <c>model=</c> (fetched with <paramref name="http"/>, relative to
    /// <paramref name="pageUri"/>) or the balance demo.
    /// </summary>
    public async Task InitializeAsync(HttpClient http, string pageUri)
    {
        var query = Query;
        if (query.GetValueOrDefault("demo") == "night")
        {
            Demo = null;
            Scene = NightDemo.Create();
            Status = "night";
            query.TryAdd("envint", "0.03");
            ApplyWeather(Scene, query);
            return;
        }
        if (query.GetValueOrDefault("demo") == "lights")
        {
            Demo = null;
            Lights = new LightsDemo(int.TryParse(query.GetValueOrDefault("count"), out var lamps) ? lamps : 96);
            Scene = Lights.Scene;
            Status = $"lights: {Lights.Lights} lights";
            query.TryAdd("envint", "0.05");
            ApplyWeather(Scene, query);
            return;
        }
        if (query.GetValueOrDefault("demo") == "meadow")
        {
            // demo=meadow&count=<n>: grass clumps culled on the GPU (C29) and trees; culling=cpu|gpu forces where.
            Demo = null;
            var clumps = int.TryParse(query.GetValueOrDefault("count"), out var n) ? n : 200_000;
            var where = Enum.TryParse<InstanceCulling>(query.GetValueOrDefault("culling"), true, out var forced) ? forced : InstanceCulling.Automatic;
            Scene = MeadowDemo.Create(clumps, where);
            // grassshadow=<m>: grass clumps farther than this cast no shadow (NodeInstances.ShadowDistance, C32).
            if (float.TryParse(query.GetValueOrDefault("grassshadow"), System.Globalization.CultureInfo.InvariantCulture, out var grassShadow))
                Scene.Nodes[0].Instances!.ShadowDistance = grassShadow;
            Status = $"meadow: {clumps:N0} grass clumps, {Scene.Nodes[1].Instances!.Count:N0} trees";
            ApplyWeather(Scene, query);
            return;
        }
        if (query.GetValueOrDefault("demo") == "crowd")
        {
            // demo=crowd&count=<n>: skinned characters as one SkinnedCrowd (C28); nodes=1 one node hierarchy per character
            // instead (for comparison); names=1 a name label per character; shadowlod=0 shadows cast by each level's own mesh
            // instead of the simpler one (SkinnedCrowd.ShadowMesh, C32).
            Demo = null;
            Crowd = new CrowdDemo(int.TryParse(query.GetValueOrDefault("count"), out var characters) ? characters : 200,
                query.GetValueOrDefault("nodes") == "1", query.GetValueOrDefault("names") == "1", query.GetValueOrDefault("shadowlod") != "0");
            Scene = Crowd.Scene;
            Status = $"crowd: {Crowd.Count} characters" + (Crowd.Crowd is null ? " as nodes" : "");
            ApplyWeather(Scene, query);
            return;
        }
        if (query.GetValueOrDefault("demo") == "live")
        {
            Demo = null;
            Live = new LiveDemo();
            Scene = Live.Scene;
            Status = "live";
            return;
        }
        if (query.GetValueOrDefault("demo") == "glass")
        {
            Demo = null;
            Scene = GlassDemo.Create();
            Status = "glass";
            query.TryAdd("envint", "0.35");
            return;
        }
        if (query.GetValueOrDefault("demo") == "lake")
        {
            Demo = null;
            Scene = LakeDemo.Create(query.GetValueOrDefault("calm") == "1");
            Status = "lake";
            ApplyWeather(Scene, query);
            return;
        }
        // demo=terrain: layered terrain material (C30); composed=1 bakes the same ground per chunk on the CPU instead.
        if (query.GetValueOrDefault("demo") == "terrain")
        {
            Demo = null;
            Scene = TerrainDemo.Create(query.GetValueOrDefault("composed") == "1");
            Status = Scene.Name;
            ApplyWeather(Scene, query);
            return;
        }
        if (query.GetValueOrDefault("demo") == "forest")
        {
            Demo = null;
            Scene = ForestDemo.Create(int.TryParse(query.GetValueOrDefault("count"), out var trees) ? trees : 2000);
            Status = $"{Scene.Name}: {Scene.Nodes.Count} trees";
            ApplyWeather(Scene, query);
            return;
        }
        if (query.TryGetValue("model", out var model) && model.Length > 0)
        {
            try
            {
                var bytes = await http.GetByteArrayAsync(model);
                var baseUri = new Uri(new Uri(pageUri), model);
                // External .gltf resources are fetched relative to the model URL before parsing.
                var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase) { [Path.GetFileName(baseUri.LocalPath)] = bytes };
                if (model.EndsWith(".gltf", StringComparison.OrdinalIgnoreCase))
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(bytes);
                    foreach (var group in new[] { "buffers", "images" })
                        if (doc.RootElement.TryGetProperty(group, out var items))
                            foreach (var item in items.EnumerateArray())
                                if (item.TryGetProperty("uri", out var uri) && uri.GetString() is { } u && !u.StartsWith("data:"))
                                    files[Uri.UnescapeDataString(u)] = await http.GetByteArrayAsync(new Uri(baseUri, u));
                }
                Open(Path.GetFileName(baseUri.LocalPath), files, query.GetValueOrDefault("clip"));
                if (Scene is not null) ApplyWeather(Scene, query);
                return;
            }
            catch (Exception e) { Error = $"Could not load {model}: {e.Message}"; }
        }
        ShowDemo();
    }

    // Weather from the query: wind=<m/s>, winddir=<degrees>, rain=<0..1>, fog=<density>.
    private static void ApplyWeather(Scene scene, Dictionary<string, string> query)
    {
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        var weather = scene.Weather;
        if (float.TryParse(query.GetValueOrDefault("wind"), culture, out var wind)) weather.Wind.Speed = wind;
        if (float.TryParse(query.GetValueOrDefault("winddir"), culture, out var degrees))
            weather.Wind.Direction = new System.Numerics.Vector3(MathF.Cos(degrees * MathF.PI / 180), 0, MathF.Sin(degrees * MathF.PI / 180));
        if (float.TryParse(query.GetValueOrDefault("rain"), culture, out var rain)) { weather.Rain = rain; weather.Wetness = Math.Min(1, rain * 1.5f); }
        if (float.TryParse(query.GetValueOrDefault("fog"), culture, out var fog)) weather.FogDensity = fog;
    }

    /// <summary>Opens files chosen by the user (a .glb, .gltf or .obj plus its .bin, .mtl and textures).</summary>
    public void OpenFiles(Dictionary<string, byte[]> files)
    {
        Error = null;
        try
        {
            var main = files.Keys.FirstOrDefault(k => k.EndsWith(".glb", StringComparison.OrdinalIgnoreCase))
                ?? files.Keys.FirstOrDefault(k => k.EndsWith(".gltf", StringComparison.OrdinalIgnoreCase))
                ?? files.Keys.FirstOrDefault(k => k.EndsWith(".obj", StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("Choose a .glb, .gltf or .obj file (plus its .bin, .mtl and textures).");
            Open(main, files, null);
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    private void Open(string name, Dictionary<string, byte[]> files, string? clip)
    {
        byte[]? Resolve(string uri) => files.TryGetValue(Uri.UnescapeDataString(uri), out var d) ? d
            : files.TryGetValue(Path.GetFileName(Uri.UnescapeDataString(uri)), out d) ? d : null;
        var clock = Stopwatch.StartNew();
        var scene = name.EndsWith(".obj", StringComparison.OrdinalIgnoreCase)
            ? ObjReader.Read(new StringReader(System.Text.Encoding.UTF8.GetString(files[name])), new ObjReadOptions { ResolveFile = Resolve })
            : GltfReader.Read(files[name], new GltfReadOptions { ResolveUri = Resolve }.UseDraco());
        scene.Name ??= Path.GetFileNameWithoutExtension(name);
        // variant=<name|index>: a material variant; annotations=1: demo hotspots.
        if (Query.GetValueOrDefault("variant") is { Length: > 0 } variant && !ConfiguratorDemo.SelectVariant(scene, variant))
            Error = $"No material variant '{variant}' (the model has {scene.MaterialVariants.Count}).";
        if (Query.GetValueOrDefault("annotations") == "1") ConfiguratorDemo.Annotate(scene);
        Demo = null;
        Scene = scene;
        _clipIndex = 0;
        if (scene.Animations.Count > 0)
        {
            var index = clip is null ? 0 : Math.Max(0, scene.Animations.FindIndex(a => string.Equals(a.Name, clip, StringComparison.OrdinalIgnoreCase)));
            _clipIndex = index;
            // still=1: keep the rest pose, like the Render Fidelity goldens.
            if (!Query.ContainsKey("still")) Player.Play(scene.Animations[index]);
        }
        Status = $"{name}: parsed in C# in {clock.ElapsedMilliseconds} ms · {scene.CountTriangles():N0} triangles · {scene.Animations.Count} clips"
            + (scene.MaterialVariants.Count > 0 ? $" · {scene.MaterialVariants.Count} variants" : "")
            + (scene.Annotations.Count > 0 ? $" · {scene.Annotations.Count} annotations" : "");
    }
}

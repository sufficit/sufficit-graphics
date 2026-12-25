// Purpose: Inspect 3D assets, convert them to GLB and render them with Sufficit.Graphics. glTF/GLB (including Draco and
//   meshopt) and OBJ load directly; FBX and USD (usd, usda, usdc, usdz) go through a local Blender in background mode.
// Usage: sufficit-graphics inspect <file|directory>...
//        sufficit-graphics convert <input> [output.glb] [--no-animations] [--blender <path>]
//        sufficit-graphics convert demo:forest <output.glb>   (the 2,000-tree forest, for comparisons with other engines)
//        sufficit-graphics render <model> <output.png> [options]   (native WebGPU, offscreen; see RenderCommand.Usage)
//        sufficit-graphics replay <capture.sgcap> <output.png> [--compare golden.png]   (a recorded frame, headless)
//        sufficit-graphics shaders <directory> [--samples 1|4] [--overwrite]   (the WGSL modules as files, to edit)
// Last modified: 2026-11-30 (WGSL export; replay of frame captures; inspect prints load notes)
using System.Diagnostics;
using Sufficit.Graphics;
using Sufficit.Graphics.Formats.Blender;
using Sufficit.Graphics.Formats.Gltf;
using Sufficit.Graphics.Formats.Gltf.Draco;
using Sufficit.Graphics.Formats.Obj;

string[] direct = [".gltf", ".glb", ".obj"];
var options = args.ToList();
var blenderPath = Option("--blender");
var animations = !options.Remove("--no-animations");
var converter = blenderPath is not null ? new BlenderConverter(blenderPath) : BlenderConverter.TryCreate();

Scene Load(string path)
{
    // The viewer's forest as a file, so that other engines can load exactly the same scene (convert demo:forest out.glb).
    // Its own sun, because the default sun and environment of this renderer are not part of a file.
    if (path == "demo:forest")
    {
        var forest = Sufficit.Graphics.Viewer.ForestDemo.Create(2000);
        forest.Add(new Node("sun")
        {
            Rotation = System.Numerics.Quaternion.CreateFromYawPitchRoll(.5f, -.85f, 0),
            Light = new Light { Kind = LightKind.Directional, Intensity = 3 }
        });
        return forest;
    }
    var extension = Path.GetExtension(path).ToLowerInvariant();
    if (extension == ".obj") return ObjReader.Load(path);
    if (BlenderConverter.Supports(path))
        return (converter ?? BlenderConverter.Create()).Load(path, new BlenderConversionOptions { Animations = animations }, new GltfReadOptions().UseDraco());
    return GltfReader.Load(path, new GltfReadOptions().UseDraco());
}

if (options.Count >= 2 && options[0] == "convert")
{
    var input = options[1];
    var output = options.Count > 2 ? options[2] : Path.ChangeExtension(input, ".glb");
    try
    {
        if (BlenderConverter.Supports(input))
        {
            var result = (converter ?? BlenderConverter.Create()).Convert(input, output, new BlenderConversionOptions { Animations = animations });
            Console.WriteLine($"Blender {result.Duration.TotalSeconds:0.0}s: {result.Summary}");
        }
        else GltfWriter.Save(Load(input), output);
    }
    catch (BlenderConversionException e)
    {
        Console.Error.WriteLine(e.Message);
        return 1;
    }
    var check = GltfReader.Load(output, new GltfReadOptions().UseDraco());
    Console.WriteLine($"{input} -> {output}: {check.CountTriangles()} triangles, {check.Materials.Count} materials, " +
        $"{check.Skins.Count} skins, {check.Animations.Count} clips, {new FileInfo(output).Length / 1024.0:0.0} KiB");
    return 0;
}

if (options.Count >= 1 && options[0] == "render") return RenderCommand.Run(args, Load);

if (options.Count >= 1 && options[0] == "replay") return ReplayCommand.Run(args);

if (options.Count >= 2 && options[0] == "shaders")
{
    // The built-in WGSL as <name>.wgsl files: edit them, then render --shaders <dir>, the desktop sample's --shaders <dir>
    // (reloaded on save) or ReloadShaders/ReloadShadersAsync.
    var samples = Option("--samples") is { } count ? int.Parse(count, System.Globalization.CultureInfo.InvariantCulture) : 4;
    var written = Sufficit.Graphics.WebGpu.WgslSources.Export(options[1], samples, overwrite: options.Contains("--overwrite"));
    Console.WriteLine($"{written.Count} WGSL module{(written.Count == 1 ? "" : "s")} written to {options[1]}{(written.Count < 8 ? " (existing files kept; --overwrite replaces them)" : "")}");
    return 0;
}

if (options.Count >= 2 && options[0] == "inspect")
{
    var files = options.Skip(1).SelectMany(p => Directory.Exists(p)
        ? Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories)
            .Where(f => direct.Contains(Path.GetExtension(f).ToLowerInvariant()) || BlenderConverter.Supports(f))
        : [p]).Order().ToList();
    int ok = 0, failed = 0, skipped = 0;
    var clock = Stopwatch.StartNew();
    foreach (var file in files)
    {
        if (BlenderConverter.Supports(file) && converter is null)
        {
            Console.WriteLine($"SKIP {Path.GetFileName(file)}: Blender not found (PATH, {BlenderConverter.EnvironmentVariable} or --blender)");
            skipped++;
            continue;
        }
        try
        {
            var start = clock.Elapsed;
            var scene = Load(file);
            var bounds = scene.ComputeBounds();
            Console.WriteLine($"OK   {Path.GetFileName(file)}: nodes={scene.Traverse().Count()} meshes={scene.Meshes.Count} tris={scene.CountTriangles()} " +
                $"materials={scene.Materials.Count} textures={scene.Textures.Count} skins={scene.Skins.Count} joints={scene.Skins.Sum(s => s.Joints.Count)} " +
                $"clips={scene.Animations.Count} size={bounds.Size.X:0.##}x{bounds.Size.Y:0.##}x{bounds.Size.Z:0.##} {(clock.Elapsed - start).TotalMilliseconds:0}ms");
            // Load-time notes (C18 T12): ignored or required extensions, derived normals and tangents, KTX2, compressed geometry.
            foreach (var note in scene.LoadNotes) Console.WriteLine($"     note {note}");
            // Every asset must also survive a GLB round trip.
            var round = GltfReader.Read(GltfWriter.ToGlb(scene));
            if (round.CountTriangles() != scene.CountTriangles() || round.Animations.Count != scene.Animations.Count)
                throw new InvalidOperationException("GLB round trip changed the content.");
            ok++;
        }
        catch (Exception e)
        {
            Console.WriteLine($"FAIL {file}: {e.GetType().Name}: {e.Message}");
            failed++;
        }
    }
    Console.WriteLine($"{ok} loaded, {failed} failed, {skipped} skipped, {clock.Elapsed.TotalSeconds:0.0}s");
    return failed == 0 ? 0 : 1;
}

Console.Error.WriteLine("Usage: sufficit-graphics inspect <file|directory>... | convert <input> [output.glb] [--no-animations] [--blender <path>] | " +
    RenderCommand.Usage + " | " + ReplayCommand.Usage + " | shaders <directory> [--samples 1|4] [--overwrite]");
return 2;

string? Option(string name)
{
    var at = options.IndexOf(name);
    if (at < 0 || at + 1 >= options.Count) return null;
    var value = options[at + 1];
    options.RemoveRange(at, 2);
    return value;
}

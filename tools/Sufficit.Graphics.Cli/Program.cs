// Purpose: Inspect 3D assets and convert them to GLB with Sufficit.Graphics.
// Usage: sufficit-graphics inspect <file|directory>...   |   sufficit-graphics convert <input> <output.glb>
//        sufficit-graphics render <model> <output.png> [options]   (native WebGPU, offscreen; see RenderCommand.Usage)
// Last modified: 2026-11-29
using System.Diagnostics;
using Sufficit.Graphics;
using Sufficit.Graphics.Formats.Gltf;
using Sufficit.Graphics.Formats.Obj;

string[] extensions = [".gltf", ".glb", ".obj"];

static Scene Load(string path) => Path.GetExtension(path).ToLowerInvariant() switch
{
    ".obj" => ObjReader.Load(path),
    _ => GltfReader.Load(path)
};

if (args.Length >= 2 && args[0] == "convert")
{
    var output = args.Length > 2 ? args[2] : Path.ChangeExtension(args[1], ".glb");
    var scene = Load(args[1]);
    GltfWriter.Save(scene, output);
    var check = GltfReader.Load(output);
    Console.WriteLine($"{args[1]} -> {output}: {check.CountTriangles()} triangles, {check.Materials.Count} materials, {new FileInfo(output).Length / 1024.0:0.0} KiB");
    return 0;
}

if (args.Length >= 1 && args[0] == "render") return RenderCommand.Run(args, Load);

if (args.Length >= 2 && args[0] == "inspect")
{
    var files = args.Skip(1).SelectMany(p => Directory.Exists(p)
        ? Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories).Where(f => extensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
        : [p]).Order().ToList();
    int ok = 0, failed = 0;
    var clock = Stopwatch.StartNew();
    foreach (var file in files)
    {
        try
        {
            var start = clock.Elapsed;
            var scene = Load(file);
            var bounds = scene.ComputeBounds();
            Console.WriteLine($"OK   {Path.GetFileName(file)}: nodes={scene.Traverse().Count()} meshes={scene.Meshes.Count} tris={scene.CountTriangles()} " +
                $"materials={scene.Materials.Count} textures={scene.Textures.Count} skins={scene.Skins.Count} joints={scene.Skins.Sum(s => s.Joints.Count)} " +
                $"clips={scene.Animations.Count} size={bounds.Size.X:0.##}x{bounds.Size.Y:0.##}x{bounds.Size.Z:0.##} {(clock.Elapsed - start).TotalMilliseconds:0}ms");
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
    Console.WriteLine($"{ok} loaded, {failed} failed, {clock.Elapsed.TotalSeconds:0.0}s");
    return failed == 0 ? 0 : 1;
}

Console.Error.WriteLine("Usage: sufficit-graphics inspect <file|directory>... | convert <input> [output.glb] | " + RenderCommand.Usage);
return 2;

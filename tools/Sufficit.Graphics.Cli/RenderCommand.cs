using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Sufficit.Graphics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Sufficit.Graphics.WebGpu.Native.Ktx2;

/// <summary>
/// <c>render</c>: draws a model offscreen with the native WebGPU executor and writes a PNG. The options mirror the
/// viewer's query options (preset, radius, fov, elev, azim, tx/ty/tz, env, tonemap, exposure, envint, skybox, bg), so a
/// capture can be compared with the browser one.
/// </summary>
internal static class RenderCommand
{
    internal const string Usage = "render <model|demo:forest|demo:night|demo:lake|demo:glass|demo:terrain [--composed 1] [--terrain high|medium|low]> <output.png> [--width 640] [--height 440] [--preset fidelity] [--radius r --fov deg --elev deg --azim deg "
        + "--tx x --ty y --tz z] [--env file.hdr|none] [--tonemap none|agx|aces|acesgamma22] [--exposure e] [--envint i] [--skybox] [--bg r,g,b] [--samples 1|4] "
        + "[--count trees] [--wind m/s] [--rain 0..1] [--fog density] [--shadows 0] [--tshadows 0] [--debug <DebugView>] [--compare golden.png] "
        + "[--sky noon|morning|sunset|dusk|night|<hours> [--lat deg] [--day n] [--haze h] [--moonphase p] [--stars s] [--adapt 0] [--skybg 0]] "
        + "[--timing] [--capture <path prefix> [--renderdoc librenderdoc.so]] [--sgcap <file.sgcap>] [--shaders <dir of name.wgsl>] "
        + "[--region x,y,w,h] [--linear <file.png>]";

    internal static int Run(string[] args, Func<string, Scene> load)
    {
        if (args.Length < 3) { Console.Error.WriteLine("Usage: sufficit-graphics " + Usage); return 2; }
        var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 3; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal)) continue;
            var key = args[i][2..];
            options[key] = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[++i] : "1";
        }
        float? Number(string key) => options.TryGetValue(key, out var text) ? float.Parse(text, CultureInfo.InvariantCulture) : null;
        var fidelity = options.GetValueOrDefault("preset") == "fidelity";
        var clock = Stopwatch.StartNew();
        if (!NativeRenderer.TryCreate(out var created, out var reason, new NativeRendererOptions
        {
            Ground = !fidelity, SampleCount = (int)(Number("samples") ?? 4),
            // --timing: GPU time per pass; --capture: a RenderDoc capture of the frame (labels on, so passes and objects are named).
            // --terrain high|medium|low: how much of a layered terrain material is shaded (TerrainQuality, C31).
            TerrainQuality = Enum.TryParse<TerrainQuality>(options.GetValueOrDefault("terrain"), true, out var terrain) ? terrain : TerrainQuality.High,
            // --skyq high|medium|low: how finely the procedural sky is evaluated into its environment (SkyQuality, C33).
            SkyQuality = Enum.TryParse<SkyQuality>(options.GetValueOrDefault("skyq"), true, out var skyQuality) ? skyQuality : SkyQuality.High,
            GpuTiming = options.ContainsKey("timing"), Labels = options.ContainsKey("capture"), RenderDocLibrary = options.GetValueOrDefault("renderdoc")
        }.UseKtx2()))
        {
            Console.Error.WriteLine($"No native GPU: {reason}");
            return 3;
        }
        using var renderer = created!;
        Console.WriteLine($"adapter: {renderer.Adapter} ({clock.ElapsedMilliseconds} ms)");
        // --shaders <dir>: WGSL modules edited from `sufficit-graphics shaders <dir>` replace the built-in ones.
        if (options.GetValueOrDefault("shaders") is { Length: > 0 } shaders)
        {
            var sources = WgslSources.Read(shaders);
            renderer.ReloadShaders(sources);
            Console.WriteLine($"shaders from {shaders}: {string.Join(", ", sources.Keys)}");
        }
        var lighting = renderer.Lighting;
        if (fidelity) lighting.UseFidelityPreset();
        lighting.ToneMapping = options.GetValueOrDefault("tonemap") switch
        {
            "none" => ToneMapping.None,
            "agx" => ToneMapping.AgX,
            "aces" => ToneMapping.Aces,
            "acesgamma22" => ToneMapping.AcesGamma22,
            _ => lighting.ToneMapping
        };
        lighting.ShowEnvironment = options.ContainsKey("skybox");
        if (options.GetValueOrDefault("bg")?.Split(',') is [var red, var green, var blue])
            lighting.Background = new Vector3(float.Parse(red, CultureInfo.InvariantCulture), float.Parse(green, CultureInfo.InvariantCulture),
                float.Parse(blue, CultureInfo.InvariantCulture));
        if (Number("envint") is { } intensity) lighting.EnvironmentIntensity = intensity;
        if (Number("exposure") is { } exposure) lighting.Exposure = exposure;
        if (Number("shadows") is 0) lighting.Shadows = false;
        if (Number("tshadows") is 0) lighting.TransmissiveShadows = false;
        // --debug <DebugView>, case-insensitive, as the viewer's debug= (basecolor, shadingnormal, wireframe, overdraw, ...).
        if (Enum.TryParse<DebugView>(options.GetValueOrDefault("debug"), ignoreCase: true, out var debugView)) lighting.DebugView = debugView;
        if (Number("envrot") is { } rotation) lighting.EnvironmentRotation = rotation * MathF.PI / 180;
        if (options.GetValueOrDefault("env") is { Length: > 0 } env)
            lighting.Environment = env == "none" ? null : EnvironmentMap.FromRadianceHdr(File.ReadAllBytes(env));
        // --sky and its options, as the viewer's sky= (C27).
        lighting.Sky = Sufficit.Graphics.Viewer.SkyQuery.Parse(key => options.GetValueOrDefault(key));
        var scene = Demo(args[1], Number, lighting) ?? load(args[1]);
        // Weather as in the viewer: wind=<m/s>, rain=<0..1>, fog=<density>.
        if (Number("wind") is { } wind) scene.Weather.Wind.Speed = wind;
        if (Number("rain") is { } rain) (scene.Weather.Rain, scene.Weather.Wetness) = (rain, Math.Min(1, rain * 1.5f));
        if (Number("fog") is { } fog) scene.Weather.FogDensity = fog;
        renderer.Load(scene, frameCamera: Number("radius") is null);
        if (Number("radius") is { } radius) PlaceCamera(renderer.Camera, radius, Number);
        var (width, height) = ((int)(Number("width") ?? 640), (int)(Number("height") ?? 440));
        var loaded = clock.ElapsedMilliseconds;
        if (options.GetValueOrDefault("capture") is { Length: > 0 } capture && !renderer.CaptureNextFrame(capture, out var why))
            Console.Error.WriteLine($"No RenderDoc capture: {why}");
        // --sgcap: record this frame as a frame capture (replay it with `replay`).
        var recording = options.GetValueOrDefault("sgcap") is { Length: > 0 } ? renderer.CaptureAsync() : null;
        var image = renderer.Render(width, height);
        var frameMs = clock.ElapsedMilliseconds - loaded;
        // --region x,y,w,h: only that region, read back from the GPU (NativeRenderer.ReadPixels, as WebGpuRenderer.ReadPixelsAsync
        // in the browser); --linear <file.png>: the frame's linear HDR scene colour, clamped. Both print the mean they read.
        if (options.GetValueOrDefault("region")?.Split(',') is [var x, var y, var w, var h])
        {
            var region = renderer.ReadPixels(new PixelRegion(int.Parse(x, CultureInfo.InvariantCulture), int.Parse(y, CultureInfo.InvariantCulture),
                int.Parse(w, CultureInfo.InvariantCulture), int.Parse(h, CultureInfo.InvariantCulture)));
            File.WriteAllBytes(args[2], region.EncodePng());
            Console.WriteLine(FormattableString.Invariant($"  region {x},{y} {region.Width}x{region.Height}: mean {region.Average()}"));
        }
        else image.SavePng(args[2]);
        if (options.GetValueOrDefault("linear") is { Length: > 1 } linearPath)
        {
            var linear = renderer.ReadPixels(source: PixelSource.LinearScene);
            File.WriteAllBytes(linearPath, linear.EncodePng());
            Console.WriteLine(FormattableString.Invariant($"  linear scene {linear.Width}x{linear.Height} -> {linearPath}: mean {linear.Average()}"));
        }
        if (recording is not null)
        {
            var sgcap = options["sgcap"];
            var recorded = recording.GetAwaiter().GetResult();
            recorded.Save(sgcap);
            Console.WriteLine($"  frame capture: {sgcap} ({recorded})");
        }
        Console.WriteLine($"{args[1]} -> {args[2]}: {width}x{height}, {renderer.Draws} draws, load {loaded} ms, first frame {frameMs} ms");
        foreach (var message in renderer.Messages) Console.WriteLine($"  {message}");
        if (renderer.LastCapture is { } file) Console.WriteLine($"  RenderDoc capture: {file}");
        if (renderer.GpuMs is { } gpu) Console.WriteLine(FormattableString.Invariant($"  GPU {gpu:0.00} ms: {string.Join(", ", renderer.Passes)}"));
        if (options.GetValueOrDefault("compare") is { Length: > 0 } golden)
        {
            var result = image.Compare(RenderedImage.Load(golden));
            Console.WriteLine(FormattableString.Invariant($"compare {golden}: mean {result.MeanDifference:0.00}, {result.OffShare * 100:0.00}% of pixels off by more than {result.Threshold}"));
        }
        return renderer.Messages.Any(m => m.Contains("Error", StringComparison.OrdinalIgnoreCase) || m.Contains("lost", StringComparison.OrdinalIgnoreCase)) ? 1 : 0;
    }

    // The viewer's demo scenes (demo=forest|night|lake|glass), with the viewer's defaults (count 2000, night envint 0.03, glass 0.35).
    private static Scene? Demo(string name, Func<string, float?> number, SceneLighting lighting)
    {
        switch (name)
        {
            case "demo:forest": return Sufficit.Graphics.Viewer.ForestDemo.Create((int)(number("count") ?? 2000));
            case "demo:glass":
                if (number("envint") is null) lighting.EnvironmentIntensity = .35f;
                return Sufficit.Graphics.Viewer.GlassDemo.Create();
            case "demo:terrain": return Sufficit.Graphics.Viewer.TerrainDemo.Create(number("composed") is > 0);
            case "demo:lake": return Sufficit.Graphics.Viewer.LakeDemo.Create(number("calm") is > 0);
            case "demo:night":
                if (number("envint") is null) lighting.EnvironmentIntensity = .03f;
                return Sufficit.Graphics.Viewer.NightDemo.Create();
            default: return null;
        }
    }

    // Fidelity-style camera, as in the viewer: (0, 0, radius) around (tx, ty, tz), optional elevation and azimuth in degrees.
    private static void PlaceCamera(OrbitCamera camera, float radius, Func<string, float?> number)
    {
        radius = Math.Max(radius, 1e-6f); // as the viewer: a zero radius puts the eye on the target
        (camera.Target, camera.Radius, camera.Alpha, camera.Beta) = (new Vector3(number("tx") ?? 0, number("ty") ?? 0, number("tz") ?? 0), radius, MathF.PI / 2, MathF.PI / 2);
        (camera.Near, camera.Far, camera.MinRadius, camera.MaxRadius) = (radius * .01f, Math.Max(radius * 100, 100), radius * .05f, radius * 40);
        if (number("fov") is { } fov) camera.FieldOfView = fov * MathF.PI / 180;
        if (number("elev") is { } elevation) camera.Beta = MathF.PI / 2 - elevation * MathF.PI / 180;
        if (number("azim") is { } azimuth) camera.Alpha = MathF.PI / 2 - azimuth * MathF.PI / 180;
    }
}

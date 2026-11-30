// Purpose: windowed desktop sample for Sufficit.Graphics.WebGpu.Native. Opens an SDL3 window, presents the same frame
//          packet the browser renders through Dawn (Vulkan, Metal or Direct3D 12), orbits the camera with the mouse,
//          plays the model's animations and follows window resizes.
// Usage:   dotnet run --project samples/Sufficit.Graphics.Desktop -- <model.glb|model.obj|demo:forest|demo:night|demo:lake>
//            [--width 1280] [--height 720] [--samples 1|4] [--env file.hdr] [--clip name] [--novsync]
//            [--spin degrees-per-second] [--frames n] [--capture out.png] [--shaders dir]
//          Left drag orbits, the wheel zooms, Space pauses the animation, N plays the next clip, Esc quits.
//          --frames stops after n frames (--capture then also saves an offscreen render of the last frame).
//          --shaders exports the WGSL modules into dir (keeping existing files), uses them, and reloads them on save.
// Last modified: 2026-11-30 (WGSL hot reload)
using System.Diagnostics;
using System.Globalization;
using SDL;
using Sufficit.Graphics;
using Sufficit.Graphics.Animation;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Desktop;
using Sufficit.Graphics.Formats.Gltf;
using Sufficit.Graphics.Formats.Gltf.Draco;
using Sufficit.Graphics.Formats.Obj;
using Sufficit.Graphics.WebGpu.Native;

if (args.Length < 1 || args[0].StartsWith("--", StringComparison.Ordinal))
{
    Console.Error.WriteLine("Usage: Sufficit.Graphics.Desktop <model|demo:forest|demo:night|demo:lake> [--width w] [--height h] [--samples 1|4] "
        + "[--env file.hdr] [--clip name] [--novsync] [--spin deg/s] [--frames n] [--capture out.png] [--shaders dir]");
    return 2;
}
var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
for (var i = 1; i < args.Length; i++)
{
    if (!args[i].StartsWith("--", StringComparison.Ordinal)) continue;
    options[args[i][2..]] = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[++i] : "1";
}
float? Number(string key) => options.TryGetValue(key, out var text) ? float.Parse(text, CultureInfo.InvariantCulture) : null;

var scene = args[0] switch
{
    "demo:forest" => Sufficit.Graphics.Viewer.ForestDemo.Create((int)(Number("count") ?? 300)),
    "demo:lake" => Sufficit.Graphics.Viewer.LakeDemo.Create(false),
    "demo:night" => Sufficit.Graphics.Viewer.NightDemo.Create(),
    var path when Path.GetExtension(path).Equals(".obj", StringComparison.OrdinalIgnoreCase) => ObjReader.Load(path),
    var path => GltfReader.Load(path, new GltfReadOptions().UseDraco())
};

using var window = new SdlWindow($"Sufficit.Graphics: {Path.GetFileName(args[0])}", (int)(Number("width") ?? 1280), (int)(Number("height") ?? 720));
if (!NativeRenderer.TryCreateForWindow(window.Handle, out var created, out var reason, new NativeRendererOptions
{
    SampleCount = (int)(Number("samples") ?? 4), VSync = !options.ContainsKey("novsync")
}))
{
    Console.Error.WriteLine($"No native GPU for the {window.Driver} window: {reason}");
    return 3;
}
using var renderer = created!;
Console.WriteLine($"window: {window.Driver}, adapter: {renderer.Adapter}");
if (args[0] == "demo:night") renderer.Lighting.EnvironmentIntensity = .03f;
if (options.GetValueOrDefault("env") is { Length: > 0 } env) renderer.Lighting.Environment = EnvironmentMap.FromRadianceHdr(File.ReadAllBytes(env));
// --shaders <dir>: WGSL hot reload. Compiler messages print with the other messages below.
using var shaders = options.GetValueOrDefault("shaders") is { Length: > 0 } shaderDirectory
    ? new ShaderWatcher(shaderDirectory, (int)(Number("samples") ?? 4)) : null;
if (shaders is not null) renderer.ReloadShaders(shaders.Current);
renderer.Load(scene);

var player = new AnimationPlayer();
var clipIndex = 0;
if (scene.Animations.Count > 0)
{
    if (options.GetValueOrDefault("clip") is { } clip)
        clipIndex = Math.Max(0, scene.Animations.FindIndex(a => string.Equals(a.Name, clip, StringComparison.OrdinalIgnoreCase)));
    player.Play(scene.Animations[clipIndex]);
}

var maxFrames = (long)(Number("frames") ?? long.MaxValue);
var spin = (Number("spin") ?? 0) * MathF.PI / 180;
var clock = Stopwatch.StartNew();
var (last, fpsStart, fpsFrames, frames, reported) = (0.0, 0.0, 0, 0L, 0);
var running = true;
while (running && frames < maxFrames)
{
    while (SdlWindow.Poll(out var e))
    {
        switch (e.Type)
        {
            case SDL_EventType.SDL_EVENT_QUIT or SDL_EventType.SDL_EVENT_WINDOW_CLOSE_REQUESTED:
                running = false;
                break;
            // Motion comes in logical units: scale to pixels so the orbit speed matches the browser's.
            case SDL_EventType.SDL_EVENT_MOUSE_MOTION when (e.motion.state & SDL_MouseButtonFlags.SDL_BUTTON_LMASK) != 0:
                renderer.Camera.Rotate(e.motion.xrel * window.PixelDensity, e.motion.yrel * window.PixelDensity);
                break;
            // SDL's positive y scrolls away from the user; the browser's positive deltaY (about 100 a notch) zooms out.
            case SDL_EventType.SDL_EVENT_MOUSE_WHEEL:
                renderer.Camera.Zoom(-e.wheel.y * 100);
                break;
            case SDL_EventType.SDL_EVENT_KEY_DOWN when e.key.key == SDL_Keycode.SDLK_ESCAPE:
                running = false;
                break;
            case SDL_EventType.SDL_EVENT_KEY_DOWN when e.key.key == SDL_Keycode.SDLK_SPACE:
                player.Paused = !player.Paused;
                break;
            case SDL_EventType.SDL_EVENT_KEY_DOWN when e.key.key == SDL_Keycode.SDLK_N && scene.Animations.Count > 1:
                clipIndex = (clipIndex + 1) % scene.Animations.Count;
                player.Play(scene.Animations[clipIndex], fadeSeconds: .25f);
                break;
        }
    }
    var now = clock.Elapsed.TotalSeconds;
    var delta = now - last;
    last = now;
    player.Update((float)delta);
    renderer.Camera.Alpha += spin * (float)delta;
    if (shaders?.TakeChanges() is { } edited)
    {
        renderer.ReloadShaders(edited);
        Console.WriteLine($"shaders reloaded: {string.Join(", ", edited.Keys)}");
    }
    var (width, height) = window.PixelSize;
    if (!renderer.Present(width, height, delta))
    {
        Thread.Sleep(10);
        continue;
    }
    frames++;
    fpsFrames++;
    for (; reported < renderer.Messages.Count; reported++) Console.WriteLine($"  {renderer.Messages[reported]}");
    if (now - fpsStart >= 1)
    {
        var fps = fpsFrames / (now - fpsStart);
        var clipName = scene.Animations.Count > 0 ? $", clip {scene.Animations[clipIndex].Name ?? clipIndex.ToString(CultureInfo.InvariantCulture)}" : "";
        window.Title = FormattableString.Invariant($"Sufficit.Graphics: {Path.GetFileName(args[0])} {width}x{height} {fps:0} fps, {renderer.Draws} draws{clipName}");
        Console.WriteLine(FormattableString.Invariant($"{width}x{height}: {fps:0.0} fps, {renderer.Draws} draws, frame {frames}"));
        (fpsStart, fpsFrames) = (now, 0);
    }
}
if (options.GetValueOrDefault("capture") is { Length: > 0 } capture)
{
    var (width, height) = window.PixelSize;
    renderer.Render(width, height).SavePng(capture);
    Console.WriteLine($"capture: {capture} ({width}x{height})");
}
return renderer.Messages.Any(m => m.Contains("Error", StringComparison.OrdinalIgnoreCase) || m.Contains("lost", StringComparison.OrdinalIgnoreCase)) ? 1 : 0;

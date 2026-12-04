using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text.Json;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Viewer;

/// <summary>
/// readback=1: exercises pixel readback (C34) for the headless test <c>tests/visual/readback.mjs</c>. When the page sets
/// <c>__sgProbeGo</c> (after its screenshot) it reads the view's output, a region and the linear scene through the main-thread
/// executor; draws the same scene on an <c>OffscreenCanvas</c> through the worker host's JSImport channel
/// (<c>WebGpuRenderer.CreateAsync(JSObject, …)</c>) and reads it, also with <c>PostPixelsAsync</c>; then draws a raw
/// texture on both and edits its pixels in place, and measures what steady frames allocate (<see cref="AllocationsAsync"/>).
/// Results go to <c>globalThis.__sgReadback</c>.
/// </summary>
[SupportedOSPlatform("browser")]
internal static partial class ReadbackProbe
{
    internal static async Task RunAsync(WebGpuRenderer view, ViewerSession session, WebGpuViewOptions options, string baseUri)
    {
        var report = new Dictionary<string, string>();
        try
        {
            await JSHost.ImportAsync(Module, new Uri(new Uri(baseUri), "readback-probe.js").ToString());
            while (!Go() || session.Scene is null) await Task.Delay(100);
            var main = await view.ReadPixelsAsync();
            Publish("main", main);
            var (w, h) = (main.Width, main.Height);
            Publish("region", await view.ReadPixelsAsync(new PixelRegion(w / 4, h / 4, w / 2, h / 2)));
            Publish("linear", await view.ReadPixelsAsync(source: PixelSource.LinearScene));
            report["alloc"] = await AllocationsAsync(session);

            var hostUrl = new Uri(new Uri(baseUri), "_content/Sufficit.Graphics.WebGpu/sufficit-graphics-webgpu-host.js").ToString();
            var host = await WebGpuRenderer.CreateAsync(OffscreenCanvas(w, h), hostUrl, options);
            await host.ResizeAsync(w, h, 1);
            Copy(view, host);
            await host.LoadAsync(session.Scene!, frameCamera: false);
            await Task.Delay(1500);
            Publish("host", await host.ReadPixelsAsync());
            await host.PostPixelsAsync(MessagePort(), "probe");

            report["hostRaw"] = await RawTextureAsync(host);
            report["mainRaw"] = await RawTextureAsync(view);
            await host.DisposeAsync();
        }
        catch (Exception e) { report["error"] = e.ToString(); }
        Done(Json(report));
    }

    // What steady frames of a still scene allocate in this runtime, with the status line held (it reads statistics and formats
    // text twice a second): the bytes over 3 frames and over 11 frames, each window holding one wait; the difference over 8
    // frames is what the frames themselves allocate (few frames: software WebGPU in CI draws about one a second). The worker's probe measures the same (WorkerReadbackProbe).
    internal static async Task<string> AllocationsAsync(ViewerSession session)
    {
        session.StatusPaused = true;
        try
        {
            await session.WaitFramesAsync(2);
            var start = GC.GetAllocatedBytesForCurrentThread();
            await session.WaitFramesAsync(3);
            var middle = GC.GetAllocatedBytesForCurrentThread();
            await session.WaitFramesAsync(11);
            var end = GC.GetAllocatedBytesForCurrentThread();
            var (shortWindow, longWindow) = (middle - start, end - middle);
            return string.Create(CultureInfo.InvariantCulture, $"{shortWindow} bytes in 3 frames, {longWindow} bytes in 11 frames: {(longWindow - shortWindow) / 8.0:0.#} bytes per frame");
        }
        finally { session.StatusPaused = false; }
    }

    // Utf8JsonWriter: no reflection in a trimmed WebAssembly build.
    internal static string Json(Dictionary<string, string> report)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            foreach (var (key, value) in report) json.WriteString(key, value);
            json.WriteEndObject();
        }
        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void Publish(string key, FramePixels pixels) =>
        Publish(key, pixels.Width, pixels.Height, pixels.Format == ImagePixelFormat.Rgba16Float ? "rgba16float" : "rgba8", pixels.Data);

    private static void Copy(WebGpuRenderer from, WebGpuRenderer to)
    {
        var (a, b) = (from.Lighting, to.Lighting);
        (b.ToneMapping, b.Exposure, b.ShowEnvironment, b.Background, b.EnvironmentIntensity, b.Environment, b.Sky) =
            (a.ToneMapping, a.Exposure, a.ShowEnvironment, a.Background, a.EnvironmentIntensity, a.Environment, a.Sky);
        (b.Bloom, b.AmbientOcclusion, b.Shadows, b.EnvironmentRotation) = (a.Bloom, a.AmbientOcclusion, a.Shadows, a.EnvironmentRotation);
        var (c, d) = (from.Camera, to.Camera);
        (d.Target, d.Radius, d.Alpha, d.Beta, d.FieldOfView, d.Near, d.Far) = (c.Target, c.Radius, c.Alpha, c.Beta, c.FieldOfView, c.Near, c.Far);
    }

    // Edit a raw map in place, then detach and reattach it on the same material.
    internal static async Task<string> RawTextureAsync(WebGpuRenderer renderer)
    {
        var texels = new byte[16 * 16 * 4];
        for (var i = 0; i < texels.Length; i += 4) (texels[i], texels[i + 3]) = (230, 255);
        var image = Image.FromPixels(16, 16, texels);
        var raw = new Scene();
        var map = new TextureReference { Texture = new Texture { Image = image } };
        var material = new Material { BaseColorTexture = map, Unlit = true };
        raw.Add(new Node("raw") { Mesh = MeshBuilder.ToMesh("raw", MeshBuilder.Plane(40, 40, material)) });
        renderer.Lighting.Sky = null;
        await renderer.LoadAsync(raw, frameCamera: false);
        (renderer.Camera.Target, renderer.Camera.Radius, renderer.Camera.Beta) = (Vector3.Zero, 5, .001f);
        await Task.Delay(500);
        var before = await Centre(renderer);
        for (var i = 0; i < texels.Length; i += 4) (texels[i], texels[i + 1]) = (0, 230);
        image.SetPixels(texels);
        await Task.Delay(500);
        var after = await Centre(renderer);
        material.BaseColorTexture = null;
        await Task.Delay(500);
        var detached = await Centre(renderer);
        material.BaseColorTexture = map;
        await Task.Delay(500);
        var reattached = await Centre(renderer);
        return string.Create(CultureInfo.InvariantCulture, $"{before.X:0.000},{before.Y:0.000},{before.Z:0.000};{after.X:0.000},{after.Y:0.000},{after.Z:0.000};{detached.X:0.000},{detached.Y:0.000},{detached.Z:0.000};{reattached.X:0.000},{reattached.Y:0.000},{reattached.Z:0.000}");
    }

    private static async Task<Vector4> Centre(WebGpuRenderer renderer)
    {
        var frame = await renderer.ReadPixelsAsync();
        return frame.GetPixel(frame.Width / 2, frame.Height / 2);
    }
}

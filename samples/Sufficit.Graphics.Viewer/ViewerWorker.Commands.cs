using System.Globalization;
using System.Runtime.InteropServices.JavaScript;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Viewer;

internal static partial class ViewerWorker
{
    // Files chosen on the page, parsed by the "open" command.
    private static Dictionary<string, byte[]> _files = new(StringComparer.OrdinalIgnoreCase);
    // Values replaced by the overlay's cost toggles, restored when a toggle is turned on again (as WebGpuDiagnostics does).
    private static float _occlusion = .6f, _bloom = .05f, _fog = .02f;

    /// <summary>The page's readback test set its go flag (readback=1, <see cref="WorkerReadbackProbe"/>).</summary>
    [JSExport]
    internal static void ProbeGo() => WorkerReadbackProbe.Go();

    /// <summary>A file chosen on the page (<c>InputFile</c>); <see cref="Command"/> "open" parses the files received.</summary>
    [JSExport]
    internal static void File(string name, byte[] data) => _files[name] = data;

    /// <summary>
    /// A control of the bar (<c>demo</c>, <c>profile</c>, <c>nudge</c>, <c>push</c>, <c>standup</c>, <c>clip</c>, <c>pause</c>,
    /// <c>speed</c>, <c>variant</c>, <c>open</c>), of an annotation (<c>annotation</c> with its index) or of the overlay
    /// (<c>debug</c>, <c>shadows</c>, <c>ssao</c>, <c>bloom</c>, <c>fog</c> with 1 or 0, <c>png</c>, <c>capture</c>).
    /// </summary>
    [JSExport]
    internal static async Task Command(string name, string value)
    {
        if (_session is not { } session) return;
        var lighting = _renderer?.Lighting;
        _ = int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number);
        var on = value == "1";
        switch (name)
        {
            case "demo": session.ShowDemo(); break;
            case "profile": session.ProfileName = value; break;
            case "nudge": session.Demo?.Push(40, session.Random.NextSingle() * MathF.Tau); break;
            case "push": session.Demo?.Push(110, MathF.PI / 2); break;
            case "standup": session.Demo?.StandUp(); break;
            case "clip": session.ClipIndex = number; break;
            case "pause": session.Player.Paused = !session.Player.Paused; break;
            case "speed":
                if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var speed)) session.Player.Speed = speed;
                break;
            case "variant": session.VariantIndex = number; break;
            case "annotation":
                if (session.Scene is { } scene && number >= 0 && number < scene.Annotations.Count) session.AnnotationClicked(scene.Annotations[number]);
                break;
            case "open":
                var files = _files;
                _files = new(StringComparer.OrdinalIgnoreCase);
                session.OpenFiles(files);
                break;
            case "debug":
                if (lighting is not null && Enum.TryParse<DebugView>(value, out var view)) lighting.DebugView = view;
                break;
            case "shadows": if (lighting is not null) lighting.Shadows = on; break;
            case "ssao":
                if (lighting is null) break;
                if (on) lighting.AmbientOcclusion = _occlusion;
                else (_occlusion, lighting.AmbientOcclusion) = (lighting.AmbientOcclusion > 0 ? lighting.AmbientOcclusion : _occlusion, 0);
                break;
            case "bloom":
                if (lighting is null) break;
                if (on) lighting.Bloom = _bloom;
                else (_bloom, lighting.Bloom) = (lighting.Bloom > 0 ? lighting.Bloom : _bloom, 0);
                break;
            case "fog":
                if (_renderer?.Scene?.Weather is not { } weather) break;
                if (on) weather.FogDensity = _fog;
                else (_fog, weather.FogDensity) = (weather.FogDensity > 0 ? weather.FogDensity : _fog, 0);
                break;
            case "capture":
                // One frame recorded into a .sgcap file; the page saves the bytes (viewer-worker-page.js).
                if (_renderer is { } recording)
                {
                    var capture = await recording.CaptureAsync();
                    Download(capture.ToArray(), "frame" + FrameCapture.FileExtension);
                }
                return;
            case "png":
                // The page encodes and saves the pixels (viewer-worker-page.js, tag "png").
                if (_renderer is { } renderer) await renderer.PostPixelsAsync(tag: "png");
                return;
        }
        PostStatus();
        PostControls();
        await LoadIfChangedAsync();
    }
}

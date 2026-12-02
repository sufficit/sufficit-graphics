using System.Globalization;
using System.Text;
using System.Text.Json;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Viewer;

/// <summary>
/// The diagnostics overlay of <c>worker=1&amp;stats=1</c>: <c>&lt;WebGpuDiagnostics&gt;</c> needs the renderer on the page, so
/// the worker writes the same rows from its statistics as JSON (<see cref="Write"/>) with each status line and the page's
/// <c>WorkerDiagnostics</c> draws them; its controls come back as commands (<see cref="ViewerWorker"/>).
/// </summary>
internal static class WorkerOverlay
{
    /// <summary>The overlay of a renderer's last statistics.</summary>
    public static string Write(WebGpuStats s, WebGpuRenderer renderer) =>
        Write(s, renderer.Diagnostics, renderer.PipelineCompilations, renderer.Lighting, renderer.Scene);

    /// <summary>The overlay: the collapsed line, the rows, the latest diagnostics (newest first) and the controls' state.</summary>
    public static string Write(WebGpuStats s, IReadOnlyList<WebGpuDiagnostic> diagnostics, IReadOnlyList<PipelineCompilation> compilations,
        SceneLighting lighting, Scene? scene, int maxDiagnostics = 8)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            json.WriteString("line", $"{s.Fps.ToString("0", CultureInfo.InvariantCulture)} fps · {s.Draws} draws · C# {Ms(s.CSharpMs)} ms · JS {Ms(s.EncodeMs)} ms"
                + (s.GpuMs is { } gpu ? $" · GPU {Ms(gpu)} ms" : "") + $" · {Kib(s.FrameBytes)} KiB/frame" + (s.Memory is { } m ? $" · {Mib(m.Total)} MiB" : ""));
            json.WriteStartArray("rows");
            Row(json, "Adapter", s.Adapter);
            if (s.Quality is { } q)
                Row(json, "Quality", q.Summary + (s.RenderScale < 1 ? $" · render scale {s.RenderScale * 100:0}%" : "")
                    + (s.PixelRatio > 0 ? FormattableString.Invariant($" · canvas ratio {s.PixelRatio:0.##}") : "") + (s.CanvasScale < 1 ? $" ({s.CanvasScale * 100:0}%)" : ""));
            Row(json, "Draws", $"{s.Draws} draws · {s.Instances} instances · {s.UpdatedObjects} objects updated");
            if (s.ShadowPasses.Total > 0) Row(json, "Shadow maps", $"{s.ShadowPasses.Rendered} drawn · {s.ShadowPasses.Cached} cached");
            Row(json, "Frame", $"{Kib(s.FrameBytes)} KiB/frame · C# {Ms(s.CSharpMs)} ms · JS {Ms(s.EncodeMs)} ms");
            if (s.GpuMs is { } gpuMs)
            {
                Row(json, "GPU", $"{Ms(gpuMs)} ms (timestamp queries)");
                foreach (var pass in s.Passes ?? [])
                    Row(json, "", $"{PassTiming.Label(pass.Kind)} {pass.Ms.ToString("0.00", CultureInfo.InvariantCulture)} ms{(pass.Count > 1 ? $" ×{pass.Count}" : "")}");
            }
            Row(json, "Resources", $"{s.Resident} resident · {s.Released} released");
            if (s.Memory is { } memory)
            {
                Row(json, "GPU memory", $"{Mib(memory.Total)} MiB (estimate)");
                Row(json, "", $"textures {Mib(memory.Textures)} · meshes {Mib(memory.Meshes)} · buffers {Mib(memory.Buffers)}");
                Row(json, "", $"targets {Mib(memory.RenderTargets)} · shadows {Mib(memory.ShadowMaps)} · environment {Mib(memory.Environment)}");
            }
            if (compilations is [.., var compiled]) Row(json, "Pipelines", compiled.ToString());
            json.WriteEndArray();
            var errors = 0;
            foreach (var d in diagnostics) if (d.Severity == WebGpuDiagnosticSeverity.Error) errors++;
            json.WriteNumber("errors", errors);
            // Newest first, as the overlay lists them.
            json.WriteStartArray("diagnostics");
            for (var i = diagnostics.Count - 1; i >= Math.Max(0, diagnostics.Count - maxDiagnostics); i--)
            {
                json.WriteStartArray();
                json.WriteStringValue(diagnostics[i].Severity.ToString());
                json.WriteStringValue(diagnostics[i].ToString());
                json.WriteEndArray();
            }
            json.WriteEndArray();
            json.WriteString("debugView", lighting.DebugView.ToString());
            json.WriteBoolean("shadows", lighting.Shadows);
            json.WriteBoolean("ssao", lighting.AmbientOcclusion > 0);
            json.WriteBoolean("bloom", lighting.Bloom > 0);
            if (scene is not null) json.WriteBoolean("fog", scene.Weather.FogDensity > 0);
            json.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void Row(Utf8JsonWriter json, string label, string value)
    {
        json.WriteStartArray();
        json.WriteStringValue(label);
        json.WriteStringValue(value);
        json.WriteEndArray();
    }

    private static string Ms(double ms) => ms.ToString("0.0", CultureInfo.InvariantCulture);
    private static string Kib(int bytes) => (bytes / 1024.0).ToString("0.0", CultureInfo.InvariantCulture);
    private static string Mib(long bytes) => (bytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture);
}

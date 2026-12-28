using System.Text;
using System.Text.Json;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// The executor's creation options as JSON, for hosts without Blazor serialization (a worker). Written field by field so
/// no reflection is needed in a trimmed WebAssembly build; names and values match the object the Blazor host sends.
/// </summary>
internal static class ExecutorOptionsJson
{
    internal static string Write(WebGpuViewOptions options, int renderer)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            json.WriteNumber("renderer", renderer);
            json.WriteString("exports", typeof(FrameExports).FullName);
            json.WriteString("assembly", typeof(FrameExports).Assembly.GetName().Name + ".dll");
            json.WriteStartArray("clearColor");
            foreach (var value in options.ClearColor) json.WriteNumberValue(value);
            json.WriteEndArray();
            json.WriteNumber("sampleCount", options.SampleCount);
            json.WriteBoolean("interactive", options.Interactive);
            json.WriteNumber("shadowMapSize", options.ShadowMapSize);
            json.WriteNumber("maxPixelRatio", options.MaxPixelRatio);
            // The floor of the canvas pixel ratio when C# asks for a smaller canvas (dynamic resolution; 0: never smaller).
            json.WriteNumber("minPixelRatio", options.DynamicResolution?.MinPixelRatio ?? 0);
            json.WriteBoolean("gpuTiming", options.GpuTiming);
            json.WriteBoolean("labels", options.Labels);
            json.WriteBoolean("progressiveTextures", options.ProgressiveTextures);
            // Optional device features C# decided to use (RenderQualityDecision); the executor asks for those the adapter has.
            json.WriteStartArray("features");
            foreach (var feature in RenderQualityDecision.Features(options)) json.WriteStringValue(feature);
            json.WriteEndArray();
            json.WriteStartObject("passKinds");
            foreach (var kind in Enum.GetValues<RenderPassKind>())
                json.WriteNumber(JsonNamingPolicy.CamelCase.ConvertName(kind.ToString()), (int)kind);
            json.WriteEndObject();
            json.WriteStartArray("passLabels");
            foreach (var label in GpuTimings.PassLabels) json.WriteStringValue(label);
            json.WriteEndArray();
            json.WriteNumber("timingQueries", GpuTimings.QueryCapacity);
            json.WriteNumber("timingRing", GpuTimings.Ring);
            json.WriteNumber("timingFrames", GpuTimings.MeanFrames);
            json.WriteNumber("timingFrameMark", GpuTimings.FrameMark);
            json.WriteStartArray("compressedTextures");
            foreach (var format in CompressedTextureFormat.Preferred)
            {
                json.WriteStartObject();
                json.WriteString("feature", format.Feature);
                json.WriteNumber("basis", format.Basis);
                json.WriteString("format", format.Format);
                json.WriteNumber("blockBytes", format.BlockBytes);
                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteStartObject("depth");
            json.WriteString("format", FrameBuilder.DepthFormat);
            json.WriteString("compare", FrameBuilder.DepthCompare);
            json.WriteNumber("clear", FrameBuilder.DepthClear);
            json.WriteEndObject();
            json.WriteStartObject("shadowFormats");
            json.WriteString("cascade", FrameBuilder.CascadeShadowFormat);
            json.WriteString("local", FrameBuilder.LocalShadowFormat);
            json.WriteString("tint", FrameBuilder.TintShadowFormat);
            json.WriteEndObject();
            json.WritePropertyName("shaders");
            WriteShaders(json, WgslSources.Resolve(null, options.SampleCount, options.HalfPrecision, options.LocalShadowTaps, options.FogSteps));
            json.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>WGSL modules by name, as an object.</summary>
    internal static string Shaders(Dictionary<string, string> shaders)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream)) WriteShaders(json, shaders);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteShaders(Utf8JsonWriter json, Dictionary<string, string> shaders)
    {
        json.WriteStartObject();
        foreach (var (name, source) in shaders) json.WriteString(name, source);
        json.WriteEndObject();
    }
}

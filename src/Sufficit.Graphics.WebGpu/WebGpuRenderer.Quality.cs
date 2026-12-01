using System.Text.Json;

namespace Sufficit.Graphics.WebGpu;

public sealed partial class WebGpuRenderer
{
    /// <summary>
    /// The quality choices made at creation from the options and the adapter: device class, MSAA, shadow map size and
    /// cascades, bloom levels, pixel ratio cap, what automatic ambient occlusion means, half precision and dynamic
    /// resolution (see <see cref="WebGpuViewOptions.Mobile"/>).
    /// </summary>
    public RenderQuality Quality { get; }

    /// <summary>
    /// The render targets' scale per axis against the canvas as it is: below 1 while dynamic resolution draws below the
    /// canvas resolution. The scene's resolution against the canvas at its full pixel ratio is this times <see cref="CanvasScale"/>.
    /// </summary>
    public float RenderScale => _scale.TargetScale;

    /// <summary>
    /// The canvas backing store's scale per axis against its full pixel ratio, as the executor reported it with the last
    /// frame: below 1 while dynamic resolution has moved its reduction to the canvas (<see cref="DynamicResolution.MinPixelRatio"/>).
    /// </summary>
    public float CanvasScale => _scale.CanvasScale;

    private readonly RenderScale _scale;

    // Raw facts from the executor's adapterFacts(): the adapter description and its optional features.
    internal sealed record AdapterFacts(string? Adapter, string[]? Features);

    // The executor options for this adapter (RenderQualityDecision decides; the executor only reports facts).
    private static (WebGpuViewOptions Applied, RenderQuality Quality) Decide(WebGpuViewOptions options, AdapterFacts? facts)
    {
        var quality = RenderQualityDecision.Decide(options, facts?.Adapter, facts?.Features);
        return (RenderQualityDecision.Apply(options, quality), quality);
    }

    // Reads adapterFacts() from the worker host's JSON without reflection.
    internal static AdapterFacts? ParseAdapterFacts(string? json)
    {
        if (string.IsNullOrEmpty(json) || json == "null") return null;
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var adapter = root.TryGetProperty("adapter", out var a) && a.ValueKind == JsonValueKind.String ? a.GetString() : null;
        var features = new List<string>();
        if (root.TryGetProperty("features", out var f) && f.ValueKind == JsonValueKind.Array)
            foreach (var item in f.EnumerateArray())
                if (item.GetString() is { } name) features.Add(name);
        return new AdapterFacts(adapter, [.. features]);
    }
}

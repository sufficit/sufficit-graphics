using System.Globalization;
using Microsoft.AspNetCore.Components;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// An opt-in inspector panel for the renderer's scene: the node tree with visibility toggles and transform readouts,
/// materials (factors, editable metallic and roughness, texture slots with their size and format), lights, material
/// variants and annotations. Clicking the canvas selects the node under the pointer (through
/// <see cref="WebGpuRenderer.Picked"/>) and highlights its parts with an emissive clone of their material; clearing the
/// selection or removing the component puts the materials back. Nothing is hooked into the renderer while the component
/// is absent, and it never polls: <c>↻</c> reads the scene again.
/// </summary>
public sealed partial class SceneInspector
{
    private const string PanelStyle = "position:absolute;top:8px;right:8px;z-index:1;width:min(26rem,calc(100% - 16px));max-height:calc(100% - 16px);"
        + "overflow:auto;padding:.35em .6em;font:12px/1.45 ui-monospace,SFMono-Regular,Menlo,Consolas,monospace;color:#d7dbe2;"
        + "background:rgba(14,17,22,.86);border-radius:4px;";
    private const string ButtonStyle = "font:inherit;color:inherit;background:#1f242c;border:1px solid #3a414c";
    private WebGpuRenderer? _hooked;
    private SceneInspection? _inspection;
    private List<Material> _materials = [];
    private List<Node> _lights = [];
    private int _nodes;
    private bool _open = true;

    /// <summary>The renderer whose <see cref="WebGpuRenderer.Scene"/> is shown (from <c>&lt;WebGpuView OnReady&gt;</c>).</summary>
    [Parameter] public WebGpuRenderer? Renderer { get; set; }
    /// <summary>Highlight the selected node with an emissive copy of its materials (parts sharing its mesh light up too).</summary>
    [Parameter] public bool Highlight { get; set; } = true;
    /// <summary>Raised when the selection changes (a click on the canvas or in the panel); null when it is cleared.</summary>
    [Parameter] public EventCallback<Node?> OnSelect { get; set; }
    /// <summary>Most tree rows shown at once (large scenes list the rest as a count).</summary>
    [Parameter] public int MaxNodes { get; set; } = 300;
    /// <summary>Extra CSS class of the panel.</summary>
    [Parameter] public string? Class { get; set; }
    /// <summary>Extra inline style, appended to the default (a translucent panel at the top right of the positioned parent).</summary>
    [Parameter] public string? Style { get; set; }

    /// <summary>The selected node, or null.</summary>
    public Node? Selected => _inspection?.Selected;

    /// <summary>Selects <paramref name="node"/> (null clears the selection), as a click on it would.</summary>
    public async Task SelectAsync(Node? node)
    {
        if (_inspection is not { } inspection) return;
        inspection.Highlight = Highlight;
        inspection.Select(node);
        await OnSelect.InvokeAsync(node);
        StateHasChanged();
    }

    /// <summary>Reads the scene again: a new scene after a load, added nodes or materials, moving transforms.</summary>
    public void Refresh()
    {
        Sync(force: true);
        StateHasChanged();
    }

    /// <inheritdoc />
    protected override void OnParametersSet()
    {
        if (!ReferenceEquals(_hooked, Renderer))
        {
            if (_hooked is not null) _hooked.Picked -= OnPicked;
            _hooked = Renderer;
            if (Renderer is not null) Renderer.Picked += OnPicked;
        }
        Sync(force: false);
    }

    // Builds the inspection for the renderer's current scene (a new one after a load) and lists materials and lights.
    private void Sync(bool force)
    {
        var scene = Renderer?.Scene;
        if (!ReferenceEquals(scene, _inspection?.Scene))
        {
            _inspection?.Unhighlight();
            _inspection = scene is null ? null : new SceneInspection(scene) { Highlight = Highlight };
            force = true;
        }
        if (!force || _inspection is null) return;
        _materials = _inspection.Materials();
        _lights = _inspection.Lights().ToList();
        _nodes = _inspection.Scene.Traverse().Count();
    }

    // A click on the canvas (primary button): select what it hit, or clear on a miss.
    private void OnPicked(PointerPick pick)
    {
        if (pick.Button != 0) return;
        _ = InvokeAsync(async () =>
        {
            Sync(force: false);
            await SelectAsync(pick.Hit?.Node);
        });
    }

    // Material and variant edits: done on the originals, then the selection is highlighted again from them.
    private void Edit(Action change)
    {
        if (_inspection is null) return;
        _inspection.WithoutHighlight(change);
        _materials = _inspection.Materials();
    }

    private static float Parse(ChangeEventArgs e) => float.TryParse(e.Value?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : 0;

    private static string VariantStyle(bool active) => active ? ButtonStyle + ";border-color:#ff9a3c" : ButtonStyle;

    private static string Number(float value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    private static string Badges(Node node)
    {
        var badges = new List<string>();
        if (node.Mesh is { } mesh) badges.Add(mesh.Primitives.Count == 1 ? "mesh" : $"mesh ×{mesh.Primitives.Count}");
        if (node.Instances is { } instances) badges.Add($"{instances.Count} instances");
        if (node.Light is not null) badges.Add("light");
        if (node.Skin is not null) badges.Add("skin");
        if (!node.Visible) badges.Add("hidden");
        return string.Join(" · ", badges);
    }

    private static string LightText(Light light)
    {
        var text = string.Create(CultureInfo.InvariantCulture, $"{light.Kind}, {light.Intensity:0.##} {(light.Kind == LightKind.Directional ? "lx" : "cd")}");
        if (light.Range is { } range) text += string.Create(CultureInfo.InvariantCulture, $", range {range:0.##} m");
        return text;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_hooked is not null) _hooked.Picked -= OnPicked;
        _inspection?.Unhighlight();
    }
}

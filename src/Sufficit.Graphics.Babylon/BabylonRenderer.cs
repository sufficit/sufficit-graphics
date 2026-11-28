using System.Numerics;
using System.Runtime.InteropServices;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.Babylon;

/// <summary>
/// Mirrors a <see cref="Scene"/> into Babylon.js. The C# scene stays authoritative: call
/// <see cref="SyncAsync"/> after changing node transforms (for example after an animation update).
/// Babylon.js must be loaded globally (<c>BABYLON</c>) by the host page.
/// </summary>
public sealed partial class BabylonRenderer : IAsyncDisposable
{
    private const string ModulePath = "./_content/Sufficit.Graphics.Babylon/sufficit-graphics-babylon.js";
    private readonly IJSObjectReference _module;
    private readonly IJSObjectReference _handle;
    private readonly DotNetObjectReference<FrameCallback> _callback;
    private readonly Dictionary<Node, int> _ids = new(ReferenceEqualityComparer.Instance);
    private readonly List<Node> _nodes = [];
    private float[] _transforms = [];

    private BabylonRenderer(IJSObjectReference module, IJSObjectReference handle, DotNetObjectReference<FrameCallback> callback)
    {
        (_module, _handle, _callback) = (module, handle, callback);
    }

    /// <summary>Scene currently mirrored.</summary>
    public Scene? Scene { get; private set; }

    /// <summary>Backend name reported by Babylon (WebGL2 or WebGPU).</summary>
    public string? EngineName { get; private set; }

    /// <summary>Creates a renderer on <paramref name="canvas"/>.</summary>
    /// <param name="js">JS runtime.</param>
    /// <param name="canvas">Target canvas element.</param>
    /// <param name="options">Engine options.</param>
    /// <param name="onFrame">Called before each rendered frame with the elapsed seconds; typically advances animation and calls <see cref="SyncAsync"/>.</param>
    public static async Task<BabylonRenderer> CreateAsync(IJSRuntime js, ElementReference canvas, BabylonViewOptions? options = null, Func<double, ValueTask>? onFrame = null)
    {
        var module = await js.InvokeAsync<IJSObjectReference>("import", ModulePath);
        var callback = DotNetObjectReference.Create(new FrameCallback(onFrame));
        var handle = await module.InvokeAsync<IJSObjectReference>("create", canvas, options ?? new BabylonViewOptions(), callback);
        var renderer = new BabylonRenderer(module, handle, callback);
        renderer.EngineName = await handle.InvokeAsync<string>("engineName");
        return renderer;
    }

    /// <summary>Replaces the displayed content with <paramref name="scene"/>.</summary>
    public async Task LoadAsync(Scene scene, bool frameCamera = true)
    {
        ArgumentNullException.ThrowIfNull(scene);
        Scene = scene;
        _ids.Clear();
        _nodes.Clear();
        foreach (var node in scene.Traverse()) { _ids[node] = _nodes.Count; _nodes.Add(node); }
        _transforms = new float[_nodes.Count * 11];
        await _handle.InvokeVoidAsync("load", BabylonPayload.Build(scene, _nodes, _ids), frameCamera);
    }

    /// <summary>Pushes node transforms and visibility from C# to Babylon.js in one call.</summary>
    public ValueTask SyncAsync()
    {
        if (Scene is null) return ValueTask.CompletedTask;
        for (var i = 0; i < _nodes.Count; i++)
        {
            var n = _nodes[i];
            var o = i * 11;
            (_transforms[o], _transforms[o + 1], _transforms[o + 2]) = (n.Translation.X, n.Translation.Y, n.Translation.Z);
            (_transforms[o + 3], _transforms[o + 4], _transforms[o + 5], _transforms[o + 6]) = (n.Rotation.X, n.Rotation.Y, n.Rotation.Z, n.Rotation.W);
            (_transforms[o + 7], _transforms[o + 8], _transforms[o + 9]) = (n.Scale.X, n.Scale.Y, n.Scale.Z);
            _transforms[o + 10] = n.Visible ? 1 : 0;
        }
        return _handle.InvokeVoidAsync("sync", MemoryMarshal.AsBytes(_transforms.AsSpan()).ToArray());
    }

    /// <summary>Frames the orbit camera on the current content.</summary>
    public ValueTask FrameAsync() => _handle.InvokeVoidAsync("frame");

    /// <summary>Statistics: meshes, vertices, draw calls of the last frame and frames per second.</summary>
    public ValueTask<BabylonStats> StatsAsync() => _handle.InvokeAsync<BabylonStats>("stats");

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        try
        {
            await _handle.InvokeVoidAsync("dispose");
            await _handle.DisposeAsync();
            await _module.DisposeAsync();
        }
        catch (JSDisconnectedException) { }
        _callback.Dispose();
    }

}

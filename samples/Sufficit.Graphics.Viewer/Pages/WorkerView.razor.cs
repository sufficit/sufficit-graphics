using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

namespace Sufficit.Graphics.Viewer.Pages;

/// <summary>
/// The page of <c>worker=1</c>: the bar, the canvas and the status line stay on the page while the scene renders in a
/// dedicated worker (<see cref="ViewerWorker"/>). The page's .NET runtime only handles the bar's controls; size, input, the
/// status line, labels and pixels travel between <c>viewer-worker-page.js</c> and the worker without it.
/// </summary>
public sealed partial class WorkerView : IAsyncDisposable
{
    private ElementReference _canvas, _labels, _status;
    private IJSObjectReference? _module;
    private DotNetObjectReference<WorkerView>? _self;
    private WorkerControls _controls = WorkerControls.None;
    private (string Message, string Hint)? _unavailable;
    private string? _overlay;

    /// <summary>The page's query; the worker reads the same address.</summary>
    [Parameter, EditorRequired] public Dictionary<string, string> Query { get; set; } = [];

    /// <inheritdoc />
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender) return;
        _self = DotNetObjectReference.Create(this);
        _module = await JS.InvokeAsync<IJSObjectReference>("import", "./viewer-worker-page.js");
        await _module.InvokeVoidAsync("start", _canvas, _labels, _status, _self, Query.ContainsKey("stats"));
    }

    /// <summary>The worker describes the controls of its scene (balance demo, clips, variants) after a load.</summary>
    [JSInvokable]
    public void Controls(string json)
    {
        _controls = WorkerControls.Parse(json);
        StateHasChanged();
    }

    /// <summary>stats=1: the worker's overlay snapshot (<see cref="WorkerOverlay"/>), every status line.</summary>
    [JSInvokable]
    public void Overlay(string json)
    {
        _overlay = json;
        StateHasChanged();
    }

    /// <summary>WebGPU (or a worker with an OffscreenCanvas) cannot be used here: the panel replaces the canvas.</summary>
    [JSInvokable]
    public void Unavailable(string message, string hint)
    {
        _unavailable = (message, hint);
        StateHasChanged();
    }

    private async Task CommandAsync(string name, string? value = null)
    {
        if (_module is not null) await _module.InvokeVoidAsync("command", name, value ?? "");
    }

    // The files are read on the page (InputFile) and handed to the worker, which parses them.
    private async Task OpenFilesAsync(InputFileChangeEventArgs e)
    {
        if (_module is null) return;
        foreach (var file in e.GetMultipleFiles(64))
        {
            using var stream = file.OpenReadStream(512L * 1024 * 1024);
            using var memory = new MemoryStream();
            await stream.CopyToAsync(memory);
            await _module.InvokeVoidAsync("file", file.Name, memory.ToArray());
        }
        await CommandAsync("open");
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_module is not null)
        {
            try
            {
                await _module.InvokeVoidAsync("stop");
                await _module.DisposeAsync();
            }
            catch (JSDisconnectedException) { }
        }
        _self?.Dispose();
    }
}

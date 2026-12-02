using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Viewer;

internal sealed partial class ViewerSession
{
    /// <summary>
    /// Advances the demos and animation by <paramref name="seconds"/> (the renderer's frame callback). Every half second it
    /// reads the renderer's statistics into <see cref="Status"/> and returns true: the host shows the new line. Other frames
    /// complete synchronously without an async method: on Mono WebAssembly a completed <c>async ValueTask</c> still allocated
    /// (80 bytes per frame AOT, 208 interpreted, measured by the readback probe), where CoreCLR allocates nothing.
    /// </summary>
    public ValueTask<bool> AdvanceAsync(double seconds) => Advance(seconds) is { } gpu ? StatusAsync(gpu) : new ValueTask<bool>(false);

    /// <summary>Calls <paramref name="frame"/> when <see cref="AdvanceAsync"/> brought a new status line, without an async method otherwise.</summary>
    public static ValueTask WhenStatus(ValueTask<bool> advance, Action frame)
    {
        if (advance.IsCompletedSuccessfully)
        {
            if (advance.Result) frame();
            return default;
        }
        return Awaited(advance, frame);

        static async ValueTask Awaited(ValueTask<bool> advance, Action frame)
        {
            if (await advance) frame();
        }
    }

    // The frame's update; returns the renderer when the status line is due.
    private WebGpuRenderer? Advance(double seconds)
    {
        Frames++;
        if (_frameWait is { } wait && Frames >= _frameTarget) { _frameWait = null; wait.TrySetResult(); }
        var gpu = Renderer;
        if (Live is not null) { Live.Update(seconds); Status = $"live: {Live.Added} shapes added, {Live.Scene.Nodes.Count - 1} alive"; }
        if (Lights is not null && !Query.ContainsKey("still")) Lights.Update(seconds);
        if (_dayLength > 0 && gpu?.Lighting.Sky is { } sky) sky.TimeOfDay = (float)((sky.TimeOfDay + 24 * seconds / _dayLength) % 24);
        if (Crowd is not null && gpu is not null && !Query.ContainsKey("still"))
        {
            var camera = gpu.Camera;
            Crowd.Update(seconds, camera.Position, camera.View * camera.Projection(gpu.Aspect));
            if (Crowd.Crowd is { } crowd) Status = $"crowd: {Crowd.Count} characters, {crowd.Evaluated} poses evaluated, {crowd.InView} in view";
        }
        if (Demo is not null) Demo.Update(seconds);
        else if (Scene is { Animations.Count: > 0 }) Player.Update((float)seconds);

        _statusClock += seconds;
        if (_statusClock <= .5 || gpu is null || StatusPaused) return null;
        _statusClock = 0;
        return gpu;
    }

    private async ValueTask<bool> StatusAsync(WebGpuRenderer gpu)
    {
        var (fps, engine) = await GpuStats(gpu);
        var prefix = Demo is not null
            ? $"Balance: {Demo.State} · profile {Demo.Profile.Name} · margin {Demo.Margin * 100:0.0} cm · lean {Demo.Lean.Length() * 57.3:0.0}°"
            : Status?.Split(" · fps")[0];
        // "picked ..." stays last: tools/bench/gpu-bench.mjs reads it to the end of the line.
        Status = $"{prefix} · fps {fps:0} · {engine}{(LastDiagnostic is null ? "" : " · " + LastDiagnostic)}{(PickedText is null ? "" : " · " + PickedText)}";
        return true;
    }

    /// <summary>Frames advanced so far.</summary>
    public long Frames { get; private set; }

    /// <summary>Holds the status line (no statistics are read), to measure what the frames alone allocate.</summary>
    public bool StatusPaused { get; set; }

    // A wait for a number of frames (WaitFramesAsync), completed by AdvanceAsync.
    private TaskCompletionSource? _frameWait;
    private long _frameTarget;

    /// <summary>Completes after <paramref name="frames"/> more frames (one task per wait, nothing per frame).</summary>
    public Task WaitFramesAsync(int frames)
    {
        _frameTarget = Frames + frames;
        return (_frameWait = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
    }

    private async Task<(double, string)> GpuStats(WebGpuRenderer gpu)
    {
        var s = await gpu.StatsAsync();
        LastStats = s;
        // "IBL ready": the requested environment (env=) is decoded and in use; captures wait for it.
        return (s.Fps, Engine(s, !EnvironmentPending && gpu.EnvironmentReady, Renderer?.Lighting.Sky?.TimeOfDay));
    }

    /// <summary>
    /// The renderer's part of the status line, from its statistics; tools/bench/gpu-bench.mjs, phone benchmarks and the
    /// visual tests read it.
    /// </summary>
    internal static string Engine(WebGpuStats s, bool environmentReady, float? skyHours)
    {
        var ready = environmentReady ? " · IBL ready" : "";
        // "GPU n ms (pass ms, ...)": timestamp queries; tools/bench/gpu-bench.mjs reads both.
        var gpuTime = s.GpuMs is { } gpuMs ? FormattableString.Invariant($" · GPU {gpuMs:0.00} ms ({string.Join(", ", s.Passes ?? [])})") : "";
        // "scale n%": dynamic resolution below the canvas resolution; "canvas ratio r": dynamic resolution reduced the canvas
        // backing store to that pixel ratio (C24); "quality ...": RenderQuality.Summary.
        var scale = s.RenderScale < 1 ? FormattableString.Invariant($" · scale {s.RenderScale * 100:0}%") : "";
        if (s.CanvasScale < 1) scale += FormattableString.Invariant($" · canvas ratio {s.PixelRatio:0.##}");
        var quality = s.Quality is { } q ? $" · quality {q.Summary}" : "";
        // "shadow maps n drawn, m cached": shadow passes of the last frame, drawn or reused (C25).
        if (s.ShadowPasses.Total > 0) quality = $" · shadow maps {s.ShadowPasses}" + quality;
        // "sky n env, x ms, y ms/frame": environments generated from the procedural sky, the C# time of the last one (C27) and
        // the sky's C# time per frame (C33).
        if (s.SkyEnvironments > 0) quality = FormattableString.Invariant($" · sky {skyHours:0.00} h, {s.SkyEnvironments} env, {s.SkyGenerationMs:0.0} ms, {s.SkyFrameMs:0.00} ms/frame") + quality;
        // "n GPU-culled": instances in sets culled by the compute pass (C29), drawn or not.
        if (s.GpuCulledInstances > 0) quality = $" · {s.GpuCulledInstances:N0} GPU-culled" + quality;
        return $"WebGPU ({s.Adapter}) · {s.Draws} draws · {s.Instances} instances · {s.UpdatedObjects} objects updated · {s.Resident} resident · {s.Released} released · {s.FrameBytes / 1024.0:0.0} KiB/frame · C# {s.CSharpMs:0.0} ms · JS {s.EncodeMs:0.0} ms{gpuTime}{scale}{quality}{ready}";
    }
}

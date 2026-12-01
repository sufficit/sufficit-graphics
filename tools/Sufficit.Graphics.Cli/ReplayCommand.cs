using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Sufficit.Graphics.WebGpu.Native.Ktx2;

/// <summary>
/// <c>replay</c>: replays a frame capture (<c>.sgcap</c>, from <c>WebGpuRenderer.CaptureAsync</c>, the overlay's capture
/// button or <c>render --sgcap</c>) headless with the native executor and writes its last frame as a PNG, without the
/// application or the scene that produced it.
/// </summary>
internal static class ReplayCommand
{
    internal const string Usage = "replay <capture.sgcap> <output.png> [--compare golden.png]";

    internal static int Run(string[] args)
    {
        if (args.Length < 3) { Console.Error.WriteLine("Usage: sufficit-graphics " + Usage); return 2; }
        FrameCapture capture;
        try { capture = FrameCapture.Load(args[1]); }
        catch (InvalidDataException e) { Console.Error.WriteLine($"{args[1]}: {e.Message}"); return 1; }
        Console.WriteLine($"{args[1]}: {capture}");
        if (!NativeRenderer.TryCreate(out var created, out var reason, new NativeRendererOptions { SampleCount = capture.SampleCount, HalfPrecision = capture.HalfPrecision, LocalShadowTaps = capture.LocalShadowTaps }.UseKtx2()))
        {
            Console.Error.WriteLine($"No native GPU: {reason}");
            return 3;
        }
        using var renderer = created!;
        Console.WriteLine($"adapter: {renderer.Adapter}");
        var image = renderer.Replay(capture);
        image.SavePng(args[2]);
        Console.WriteLine($"{args[1]} -> {args[2]}: {image.Width}x{image.Height}");
        foreach (var diagnostic in renderer.Diagnostics) Console.WriteLine($"  {diagnostic}");
        var compare = Array.IndexOf(args, "--compare");
        if (compare > 0 && compare + 1 < args.Length)
        {
            var result = image.Compare(RenderedImage.Load(args[compare + 1]));
            Console.WriteLine(FormattableString.Invariant($"compare {args[compare + 1]}: mean {result.MeanDifference:0.00}, {result.OffShare * 100:0.00}% of pixels off by more than {result.Threshold}"));
        }
        return renderer.Diagnostics.Any(d => d.Severity == WebGpuDiagnosticSeverity.Error) ? 1 : 0;
    }
}

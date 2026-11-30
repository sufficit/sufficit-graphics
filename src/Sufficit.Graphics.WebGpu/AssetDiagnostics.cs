using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Turns the reader's <see cref="Scene.LoadNotes"/> into diagnostics when a renderer loads a scene: ignored extensions
/// as <see cref="WebGpuDiagnosticCode.UnsupportedExtension"/> warnings, the rest as <see cref="WebGpuDiagnosticCode.AssetInfo"/>.
/// </summary>
internal static class AssetDiagnostics
{
    internal static IEnumerable<WebGpuDiagnostic> From(Scene scene, WebGpuDiagnosticSource source)
    {
        foreach (var note in scene.LoadNotes)
            yield return note.Kind == AssetNoteKind.IgnoredExtension
                ? new WebGpuDiagnostic(WebGpuDiagnosticCode.UnsupportedExtension, WebGpuDiagnosticSeverity.Warning, source, note.Message, note.Subject)
                : new WebGpuDiagnostic(WebGpuDiagnosticCode.AssetInfo, WebGpuDiagnosticSeverity.Info, source, note.Message, note.Subject ?? note.Kind.ToString());
    }

    /// <summary>A native renderer without a KTX2 transcoder loading KTX2 textures: say so once, at load, naming the package.</summary>
    internal static WebGpuDiagnostic? MissingKtx2(Scene scene, bool hasTranscoder, WebGpuDiagnosticSource source)
    {
        if (hasTranscoder) return null;
        var count = 0;
        foreach (var image in scene.Images) if (image.MimeType == "image/ktx2") count++;
        return count == 0 ? null : new WebGpuDiagnostic(WebGpuDiagnosticCode.Ktx2Unavailable, WebGpuDiagnosticSeverity.Warning, source,
            $"The scene has {count} KTX2 image{(count == 1 ? "" : "s")} but no transcoder: they are drawn white. Reference "
            + "Sufficit.Graphics.WebGpu.Native.Ktx2 and call new NativeRendererOptions().UseKtx2().", "image/ktx2");
    }
}

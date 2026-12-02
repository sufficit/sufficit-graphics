namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Decides how a texture larger than the device's <c>maxTextureDimension2D</c> is uploaded, before any executor sees it:
/// encoded images are halved (both sides, rounding down) until they fit, the size both executors then decode to; KTX2
/// files carry their own levels and are replaced by a white texel. Each case is reported once as
/// <see cref="WebGpuDiagnosticCode.TextureTooLarge"/>. Textures within the limit are untouched and cost one header read.
/// </summary>
internal static class TextureSizeLimit
{
    /// <summary>The limit every WebGPU device has (the specification's default), used until a device reports its own.</summary>
    internal const int Default = 8192;

    /// <summary>A 1x1 white PNG, uploaded in place of a texture that cannot be scaled.</summary>
    internal static ReadOnlyMemory<byte> WhitePng { get; } = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAC0lEQVR4nGP4DwQACfsD/fteaysAAAAASUVORK5CYII=");

    /// <summary>The size after halving until both sides are at most <paramref name="maxDimension"/>.</summary>
    internal static (int Width, int Height) Fit(int width, int height, int maxDimension)
    {
        if (maxDimension <= 0) return (width, height);
        while (width > maxDimension || height > maxDimension) (width, height) = (Math.Max(1, width / 2), Math.Max(1, height / 2));
        return (width, height);
    }

    /// <summary>
    /// What to upload for texture <paramref name="id"/>: the data to send (the original, or <see cref="WhitePng"/>), its MIME
    /// type, and the size to decode to (0 keeps the image's own). <paramref name="diagnostic"/> is set when the texture does
    /// not fit.
    /// </summary>
    internal static (ReadOnlyMemory<byte> Data, string Mime, int Width, int Height) Plan(int id, ReadOnlyMemory<byte> data, string mime, int maxDimension,
        WebGpuDiagnosticSource source, out WebGpuDiagnostic? diagnostic)
    {
        diagnostic = null;
        if (maxDimension <= 0) return (data, mime, 0, 0);
        var span = data.Span;
        if (TextureFootprint.TryReadKtx2Size(span, out var kw, out var kh))
        {
            if (Math.Max(kw, kh) <= maxDimension) return (data, mime, 0, 0);
            diagnostic = Report(id, source, mime, $"Texture {id} ({kw}×{kh}, KTX2) exceeds the device's maximum texture size of {maxDimension} and cannot be scaled: it is drawn white.");
            return (WhitePng, "image/png", 0, 0);
        }
        if (!TextureFootprint.TryReadSize(span, mime, out var width, out var height) || Math.Max(width, height) <= maxDimension) return (data, mime, 0, 0);
        var (w, h) = Fit(width, height, maxDimension);
        diagnostic = Report(id, source, mime, $"Texture {id} ({width}×{height}) exceeds the device's maximum texture size of {maxDimension}: it is uploaded at {w}×{h}.");
        return (data, mime, w, h);
    }

    /// <summary>
    /// What to upload for texture <paramref name="id"/> made from <paramref name="image"/>: encoded images as in the other
    /// overload; raw images with the MIME type naming their GPU format (<see cref="RawTexels"/>) and their size, halved in C#
    /// with a box filter when they do not fit.
    /// </summary>
    internal static (ReadOnlyMemory<byte> Data, string Mime, int Width, int Height) Plan(int id, Assets.Image image, bool srgb, int maxDimension,
        WebGpuDiagnosticSource source, out WebGpuDiagnostic? diagnostic)
    {
        if (!image.IsRaw) return Plan(id, image.Data, image.MimeType, maxDimension, source, out diagnostic);
        diagnostic = null;
        var mime = RawTexels.Mime(image.PixelFormat, srgb);
        var (width, height, data) = (image.Width, image.Height, image.Data);
        if (maxDimension <= 0 || Math.Max(width, height) <= maxDimension) return (data, mime, width, height);
        var (w, h) = Fit(width, height, maxDimension);
        diagnostic = Report(id, source, mime, $"Texture {id} ({width}×{height}, raw) exceeds the device's maximum texture size of {maxDimension}: it is uploaded at {w}×{h}.");
        while (width > w || height > h)
        {
            (width, height, var halved) = RawTexels.Halve(image.PixelFormat, width, height, data.Span);
            data = halved;
        }
        return (data, mime, width, height);
    }

    private static WebGpuDiagnostic Report(int id, WebGpuDiagnosticSource source, string mime, string message) =>
        new(WebGpuDiagnosticCode.TextureTooLarge, WebGpuDiagnosticSeverity.Warning, source, message, mime, id);
}

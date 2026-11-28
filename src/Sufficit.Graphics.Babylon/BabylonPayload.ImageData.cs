namespace Sufficit.Graphics.Babylon;

internal static partial class BabylonPayload
{
    internal sealed record ImageData(string MimeType, byte[] Data, string? Name);
}

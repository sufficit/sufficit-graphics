namespace Sufficit.Graphics.Babylon;

internal static partial class BabylonPayload
{
    internal sealed record TextureData(int Image, int TexCoord, float Scale, float[]? Transform, int WrapS, int WrapT, int Filter);
}

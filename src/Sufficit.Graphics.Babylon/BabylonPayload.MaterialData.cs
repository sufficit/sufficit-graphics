namespace Sufficit.Graphics.Babylon;

internal static partial class BabylonPayload
{
    internal sealed record MaterialData(string? Name, float[] BaseColor, float Metallic, float Roughness, float[] Emissive, float EmissiveStrength,
        int AlphaMode, float AlphaCutoff, bool DoubleSided, bool Unlit, TextureData? BaseColorTexture, TextureData? MetallicRoughnessTexture,
        TextureData? NormalTexture, TextureData? OcclusionTexture, TextureData? EmissiveTexture);
}

using WebGpuSharp;

namespace Sufficit.Graphics.WebGpu.Native;

/// <summary>
/// Translates the WebGPU names that C# sends to the executors ("depth32float", "greater", "line-strip", glTF wrap codes)
/// into native enums. The browser executor passes the same strings to <c>navigator.gpu</c> unchanged.
/// </summary>
internal static class GpuEnums
{
    internal static TextureFormat TextureFormatOf(string format) => format switch
    {
        "depth32float" => TextureFormat.Depth32Float,
        "depth24plus" => TextureFormat.Depth24Plus,
        "depth16unorm" => TextureFormat.Depth16Unorm,
        "rgba8unorm" => TextureFormat.RGBA8Unorm,
        "rgba8unorm-srgb" => TextureFormat.RGBA8UnormSrgb,
        "rgba16float" => TextureFormat.RGBA16Float,
        "r8unorm" => TextureFormat.R8Unorm,
        _ => throw new NotSupportedException($"Texture format {format} is not mapped.")
    };

    internal static CompareFunction CompareOf(string compare) => compare switch
    {
        "greater" => CompareFunction.Greater,
        "greater-equal" => CompareFunction.GreaterEqual,
        "less" => CompareFunction.Less,
        "less-equal" => CompareFunction.LessEqual,
        _ => throw new NotSupportedException($"Depth compare {compare} is not mapped.")
    };

    internal static WebGpuSharp.PrimitiveTopology TopologyOf(string topology) => topology switch
    {
        "point-list" => WebGpuSharp.PrimitiveTopology.PointList,
        "line-list" => WebGpuSharp.PrimitiveTopology.LineList,
        "line-strip" => WebGpuSharp.PrimitiveTopology.LineStrip,
        "triangle-strip" => WebGpuSharp.PrimitiveTopology.TriangleStrip,
        _ => WebGpuSharp.PrimitiveTopology.TriangleList
    };

    /// <summary>glTF sampler wrap code (33071 clamp, 33648 mirrored repeat, else repeat).</summary>
    internal static AddressMode WrapOf(int gl) => gl switch
    {
        33071 => AddressMode.ClampToEdge,
        33648 => AddressMode.MirrorRepeat,
        _ => AddressMode.Repeat
    };

    /// <summary>WebGPU feature names of the compressed texture formats (see <see cref="CompressedTextureFormat"/>).</summary>
    internal static FeatureName FeatureOf(string feature) => feature switch
    {
        "texture-compression-bc" => FeatureName.TextureCompressionBC,
        "texture-compression-astc" => FeatureName.TextureCompressionASTC,
        "texture-compression-etc2" => FeatureName.TextureCompressionETC2,
        _ => throw new NotSupportedException($"Feature {feature} is not mapped.")
    };

    /// <summary>Compressed texture formats of <see cref="CompressedTextureFormat"/>, plain or sRGB.</summary>
    internal static TextureFormat CompressedFormatOf(string format, bool srgb) => format switch
    {
        "bc7-rgba-unorm" => srgb ? TextureFormat.BC7RGBAUnormSrgb : TextureFormat.BC7RGBAUnorm,
        "astc-4x4-unorm" => srgb ? TextureFormat.ASTC4x4UnormSrgb : TextureFormat.ASTC4x4Unorm,
        "etc2-rgba8unorm" => srgb ? TextureFormat.ETC2RGBA8UnormSrgb : TextureFormat.ETC2RGBA8Unorm,
        _ => throw new NotSupportedException($"Compressed format {format} is not mapped.")
    };
}

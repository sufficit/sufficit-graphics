namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Registers the Draco decoder on <see cref="GltfReadOptions"/>.</summary>
public static class DracoReadOptionsExtensions
{
    /// <summary>Sets <see cref="GltfReadOptions.DracoDecoder"/> to <see cref="DracoDecoder.Instance"/> and returns the options.</summary>
    public static GltfReadOptions UseDraco(this GltfReadOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.DracoDecoder = DracoDecoder.Instance;
        return options;
    }
}

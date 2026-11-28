namespace Sufficit.Graphics.Formats.Gltf;

/// <summary>Invalid or unsupported glTF content.</summary>
public sealed class GltfException(string message, Exception? inner = null) : Exception(message, inner);

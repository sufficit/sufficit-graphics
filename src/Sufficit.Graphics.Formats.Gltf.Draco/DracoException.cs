namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Raised when a Draco bitstream is malformed or uses a feature the decoder does not support.</summary>
public sealed class DracoException(string message) : Exception(message);

using System.Diagnostics;

namespace Sufficit.Graphics.Formats.Gltf;

/// <summary>Traces of the glTF reader under <see cref="GraphicsTelemetry.Name"/>: reads, Draco and meshopt decoding.</summary>
internal static class GltfTelemetry
{
    internal static ActivitySource Source { get; } = new(GraphicsTelemetry.Name);
}

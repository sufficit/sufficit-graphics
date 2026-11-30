using System.Text.Json;

namespace Sufficit.Graphics.Formats.Gltf;

public sealed partial class GltfReader
{
    private readonly Dictionary<int, byte[]> _meshoptViews = [];

    // A buffer view compressed with EXT_meshopt_compression: the extension names the buffer and range that hold the
    // compressed bytes; the parent view only describes the decoded layout (its own buffer is a fallback for loaders
    // without the extension, and may have no data at all).
    private ReadOnlyMemory<byte> DecodeMeshopt(int index, JsonElement view, JsonElement extension)
    {
        if (_meshoptViews.TryGetValue(index, out var cached)) return cached;
        var buffer = Buffer(Required(extension, "buffer").GetInt32());
        var offset = Int(extension, "byteOffset", 0);
        var length = Required(extension, "byteLength").GetInt32();
        var stride = Required(extension, "byteStride").GetInt32();
        var count = Required(extension, "count").GetInt32();
        if (offset < 0 || length < 0 || offset + length > buffer.Length) throw new GltfException($"bufferViews[{index}] compressed data exceeds its buffer.");
        if (count < 0 || stride <= 0 || (long)count * stride != Required(view, "byteLength").GetInt32())
            throw new GltfException($"bufferViews[{index}] byteLength does not match the meshopt count and stride.");
        using var activity = GltfTelemetry.Source.StartActivity("graphics.meshopt.decode");
        var source = buffer.AsSpan(offset, length);
        var decoded = new byte[count * stride];
        var mode = Required(extension, "mode").GetString();
        var filter = extension.TryGetProperty("filter", out var f) ? f.GetString() : "NONE";
        switch (mode)
        {
            case "ATTRIBUTES":
                MeshoptDecoder.DecodeAttributes(source, count, stride, decoded);
                switch (filter)
                {
                    case "NONE": break;
                    case "OCTAHEDRAL": MeshoptDecoder.FilterOctahedral(decoded, count, stride); break;
                    case "QUATERNION": MeshoptDecoder.FilterQuaternion(decoded, count, stride); break;
                    case "EXPONENTIAL": MeshoptDecoder.FilterExponential(decoded, count, stride); break;
                    default: throw new GltfException($"bufferViews[{index}] uses the unknown meshopt filter '{filter}'.");
                }
                break;
            case "TRIANGLES": MeshoptDecoder.DecodeTriangles(source, count, stride, decoded); break;
            case "INDICES": MeshoptDecoder.DecodeIndexSequence(source, count, stride, decoded); break;
            default: throw new GltfException($"bufferViews[{index}] uses the unknown meshopt mode '{mode}'.");
        }
        return _meshoptViews[index] = decoded;
    }
}

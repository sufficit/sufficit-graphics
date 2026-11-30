using System.Text.Json;

namespace Sufficit.Graphics.Formats.Gltf;

public sealed partial class GltfReader
{
    private const string DracoMissingMessage =
        "The asset uses KHR_draco_mesh_compression. Reference the Sufficit.Graphics.Formats.Gltf.Draco package and set " +
        "GltfReadOptions.DracoDecoder (for example options.UseDraco()).";

    // Accessor data produced by the Draco decoder for the primitive being read; regular accessors are untouched.
    private readonly Dictionary<int, float[]> _decodedAccessors = [];
    private readonly Dictionary<int, uint[]> _decodedIndices = [];
    private uint[]? _dracoIndices;

    private void ClearDecoded()
    {
        _decodedAccessors.Clear();
        _decodedIndices.Clear();
        _dracoIndices = null;
    }

    private void DecodeDraco(JsonElement primitive, JsonElement attributes, JsonElement extension)
    {
        ClearDecoded();
        var decoder = _options.DracoDecoder ?? throw new GltfException(DracoMissingMessage);
        _dracoPrimitives++;
        var view = BufferView(Required(extension, "bufferView").GetInt32(), out _);
        DracoDecodedMesh mesh;
        try
        {
            using var activity = GltfTelemetry.Source.StartActivity("graphics.draco.decode");
            mesh = decoder.Decode(view.Span);
        }
        catch (Exception e) when (e is not GltfException)
        {
            throw new GltfException($"Draco decoding failed: {e.Message}");
        }
        _dracoIndices = mesh.Indices;

        foreach (var entry in Required(extension, "attributes").EnumerateObject())
        {
            if (Index(attributes, entry.Name) is not { } accessorIndex) continue; // The spec ignores Draco-only attributes.
            if (!mesh.Attributes.TryGetValue(entry.Value.GetInt32(), out var attribute))
                throw new GltfException($"Draco data has no attribute {entry.Value.GetInt32()} for {entry.Name}.");
            var accessor = Item("accessors", accessorIndex);
            var components = ComponentCount(Required(accessor, "type").GetString()!);
            if (attribute.Components != components)
                throw new GltfException($"Draco attribute {entry.Name} has {attribute.Components} components; accessors[{accessorIndex}] has {components}.");
            if (Required(accessor, "count").GetInt32() != mesh.VertexCount)
                throw new GltfException($"accessors[{accessorIndex}].count does not match the {mesh.VertexCount} decoded Draco vertices.");
            var values = attribute.Values;
            var normalized = accessor.TryGetProperty("normalized", out var n) && n.GetBoolean();
            if (attribute.IsInteger && normalized)
            {
                var componentType = Required(accessor, "componentType").GetInt32();
                values = values.Select(v => Normalize(v, componentType)).ToArray();
            }
            _decodedAccessors[accessorIndex] = values;
        }
        if (Index(primitive, "indices") is { } indices)
        {
            if (Required(Item("accessors", indices), "count").GetInt32() != mesh.Indices.Length)
                throw new GltfException($"accessors[{indices}].count does not match the {mesh.Indices.Length} decoded Draco indices.");
            _decodedIndices[indices] = mesh.Indices;
        }
    }

    private static float Normalize(float value, int componentType) => componentType switch
    {
        5120 => Math.Max(value / 127f, -1f),
        5121 => value / 255f,
        5122 => Math.Max(value / 32767f, -1f),
        5123 => value / 65535f,
        _ => value
    };
}

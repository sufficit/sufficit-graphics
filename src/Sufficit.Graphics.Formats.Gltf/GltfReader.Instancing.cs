using System.Numerics;
using System.Text.Json;

namespace Sufficit.Graphics.Formats.Gltf;

public sealed partial class GltfReader
{
    // EXT_mesh_gpu_instancing: TRANSLATION (VEC3 float), ROTATION (VEC4 float or normalized integers) and SCALE (VEC3
    // float) accessors of equal count. Other (application-specific, "_"-prefixed) attributes are ignored.
    private NodeInstances? ReadInstances(JsonElement extension)
    {
        if (!extension.TryGetProperty("attributes", out var attributes) || attributes.ValueKind != JsonValueKind.Object) return null;
        var translations = Index(attributes, "TRANSLATION") is { } t ? ReadVector3(t) : [];
        var rotations = Index(attributes, "ROTATION") is { } r ? ReadVector4(r) : [];
        var scales = Index(attributes, "SCALE") is { } s ? ReadVector3(s) : [];
        var quaternions = new Quaternion[rotations.Length];
        for (var i = 0; i < rotations.Length; i++) quaternions[i] = new Quaternion(rotations[i].X, rotations[i].Y, rotations[i].Z, rotations[i].W);
        try
        {
            return new NodeInstances(translations, quaternions, scales);
        }
        catch (ArgumentException e)
        {
            throw new GltfException($"{GltfExtensions.MeshGpuInstancing}: {e.Message}");
        }
    }
}

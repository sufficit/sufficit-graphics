using System.Numerics;
using System.Text.Json;

namespace Sufficit.Graphics.Formats.Gltf;

public sealed partial class GltfWriter
{
    // EXT_mesh_gpu_instancing: one float accessor per component that differs from its default (the extension needs at
    // least one attribute, so an all-identity set still writes its translations).
    private void WriteInstances(Utf8JsonWriter w, NodeInstances instances)
    {
        var count = instances.Count;
        var (translations, rotations, scales) = (instances.HasTranslations, instances.HasRotations, instances.HasScales);
        if (!rotations && !scales) translations = true;
        w.WriteStartObject(GltfExtensions.MeshGpuInstancing);
        w.WriteStartObject("attributes");
        if (translations)
        {
            var values = new Vector3[count];
            for (var i = 0; i < count; i++) values[i] = instances.Translation(i);
            w.WriteNumber("TRANSLATION", Accessor(values, 5126, "VEC3", null));
        }
        if (rotations)
        {
            var values = new Quaternion[count];
            for (var i = 0; i < count; i++) values[i] = instances.Rotation(i);
            w.WriteNumber("ROTATION", Accessor(values, 5126, "VEC4", null));
        }
        if (scales)
        {
            var values = new Vector3[count];
            for (var i = 0; i < count; i++) values[i] = instances.Scale(i);
            w.WriteNumber("SCALE", Accessor(values, 5126, "VEC3", null));
        }
        w.WriteEndObject();
        w.WriteEndObject();
    }
}

using System.Numerics;
using System.Text.Json;
using Sufficit.Graphics.Animation;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.Formats.Gltf;

public sealed partial class GltfWriter
{
    private void WriteNodes(Utf8JsonWriter w)
    {
        w.WriteStartArray("nodes");
        foreach (var node in _nodes)
        {
            w.WriteStartObject();
            if (node.Name is { } name) w.WriteString("name", name);
            if (node.Children.Count > 0)
            {
                w.WriteStartArray("children");
                foreach (var child in node.Children) w.WriteNumberValue(_ids[child]);
                w.WriteEndArray();
            }
            if (node.Translation != Vector3.Zero) WriteArray(w, "translation", [node.Translation.X, node.Translation.Y, node.Translation.Z]);
            if (node.Rotation != Quaternion.Identity) WriteArray(w, "rotation", [node.Rotation.X, node.Rotation.Y, node.Rotation.Z, node.Rotation.W]);
            if (node.Scale != Vector3.One) WriteArray(w, "scale", [node.Scale.X, node.Scale.Y, node.Scale.Z]);
            if (node.Mesh is { } mesh) w.WriteNumber("mesh", _ids[mesh]);
            if (node.Skin is { } skin) w.WriteNumber("skin", _ids[skin]);
            if (node.Camera is { } camera) w.WriteNumber("camera", _ids[camera]);
            if (node.MorphWeights is { Length: > 0 } weights) WriteArray(w, "weights", weights);
            var instances = node.Mesh is null ? null : node.Instances;
            if (node.Light is not null || instances is not null)
            {
                w.WriteStartObject("extensions");
                if (node.Light is { } light)
                {
                    w.WriteStartObject(GltfExtensions.LightsPunctual);
                    w.WriteNumber("light", _ids[light]);
                    w.WriteEndObject();
                }
                if (instances is not null) WriteInstances(w, instances);
                w.WriteEndObject();
            }
            if (node.Extras.Count > 0)
            {
                w.WriteStartObject("extras");
                foreach (var (key, value) in node.Extras) w.WriteString(key, value);
                w.WriteEndObject();
            }
            w.WriteEndObject();
        }
        w.WriteEndArray();
    }

    private void WriteMeshes(Utf8JsonWriter w)
    {
        if (_meshes.Count == 0) return;
        w.WriteStartArray("meshes");
        foreach (var mesh in _meshes)
        {
            w.WriteStartObject();
            if (mesh.Name is { } name) w.WriteString("name", name);
            if (mesh.MorphWeights.Length > 0) WriteArray(w, "weights", mesh.MorphWeights);
            var names = mesh.Primitives.FirstOrDefault()?.Targets.Select(t => t.Name).ToArray();
            if (names is { Length: > 0 } && names.All(n => n is not null))
            {
                w.WriteStartObject("extras");
                w.WriteStartArray("targetNames");
                foreach (var n in names) w.WriteStringValue(n);
                w.WriteEndArray();
                w.WriteEndObject();
            }
            w.WriteStartArray("primitives");
            foreach (var p in mesh.Primitives)
            {
                w.WriteStartObject();
                w.WriteStartObject("attributes");
                w.WriteNumber("POSITION", Accessor(p.Positions, 5126, "VEC3", 34962, minMax: true));
                if (p.Normals is not null) w.WriteNumber("NORMAL", Accessor(p.Normals, 5126, "VEC3", 34962));
                if (p.Tangents is not null) w.WriteNumber("TANGENT", Accessor(p.Tangents, 5126, "VEC4", 34962));
                for (var i = 0; i < p.TexCoords.Count; i++) w.WriteNumber($"TEXCOORD_{i}", Accessor(p.TexCoords[i], 5126, "VEC2", 34962));
                if (p.Colors is not null) w.WriteNumber("COLOR_0", Accessor(p.Colors, 5126, "VEC4", 34962));
                if (p.Joints is not null) w.WriteNumber("JOINTS_0", Accessor(p.Joints, 5123, "VEC4", 34962));
                if (p.Weights is not null) w.WriteNumber("WEIGHTS_0", Accessor(p.Weights, 5126, "VEC4", 34962));
                w.WriteEndObject();
                if (p.Indices is { } indices)
                {
                    var max = indices.Length == 0 ? 0 : indices.Max();
                    w.WriteNumber("indices", max <= ushort.MaxValue
                        ? Accessor(indices.Select(i => (ushort)i).ToArray(), 5123, "SCALAR", 34963)
                        : Accessor(indices, 5125, "SCALAR", 34963));
                }
                if (p.DefaultMaterial is { } material) w.WriteNumber("material", _ids[material]);
                WriteVariantMappings(w, p);
                if (p.Topology != PrimitiveTopology.Triangles) w.WriteNumber("mode", (int)p.Topology);
                if (p.Targets.Count > 0)
                {
                    w.WriteStartArray("targets");
                    foreach (var target in p.Targets)
                    {
                        w.WriteStartObject();
                        if (target.Positions is not null) w.WriteNumber("POSITION", Accessor(target.Positions, 5126, "VEC3", 34962, minMax: true));
                        if (target.Normals is not null) w.WriteNumber("NORMAL", Accessor(target.Normals, 5126, "VEC3", 34962));
                        if (target.Tangents is not null) w.WriteNumber("TANGENT", Accessor(target.Tangents, 5126, "VEC3", 34962));
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();
                }
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        w.WriteEndArray();
    }
}

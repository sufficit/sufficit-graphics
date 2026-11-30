using System.Numerics;
using System.Text.Json;
using Sufficit.Graphics.Animation;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.Formats.Gltf;

public sealed partial class GltfWriter
{
    private void WriteSkins(Utf8JsonWriter w)
    {
        if (_skins.Count == 0) return;
        w.WriteStartArray("skins");
        foreach (var skin in _skins)
        {
            w.WriteStartObject();
            if (skin.Name is { } name) w.WriteString("name", name);
            w.WriteStartArray("joints");
            foreach (var joint in skin.Joints) w.WriteNumberValue(_ids[joint]);
            w.WriteEndArray();
            if (skin.InverseBindMatrices.Length > 0) w.WriteNumber("inverseBindMatrices", Accessor(skin.InverseBindMatrices, 5126, "MAT4", null));
            if (skin.Skeleton is { } root && _ids.TryGetValue(root, out var id)) w.WriteNumber("skeleton", id);
            w.WriteEndObject();
        }
        w.WriteEndArray();
    }

    private void WriteAnimations(Utf8JsonWriter w)
    {
        var clips = _scene.Animations.Where(a => a.Channels.Any(c => _ids.ContainsKey(c.Target))).ToList();
        if (clips.Count == 0) return;
        w.WriteStartArray("animations");
        foreach (var clip in clips)
        {
            var samplers = new List<AnimationSampler>();
            var ids = new Dictionary<AnimationSampler, int>(ReferenceEqualityComparer.Instance);
            w.WriteStartObject();
            if (clip.Name is { } name) w.WriteString("name", name);
            w.WriteStartArray("channels");
            foreach (var channel in clip.Channels.Where(c => _ids.ContainsKey(c.Target)))
            {
                if (!ids.TryGetValue(channel.Sampler, out var s)) { s = ids[channel.Sampler] = samplers.Count; samplers.Add(channel.Sampler); }
                w.WriteStartObject();
                w.WriteNumber("sampler", s);
                w.WriteStartObject("target");
                w.WriteNumber("node", _ids[channel.Target]);
                w.WriteString("path", channel.Path.ToString().ToLowerInvariant());
                w.WriteEndObject();
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteStartArray("samplers");
            foreach (var sampler in samplers)
            {
                var type = sampler.Components switch { 3 => "VEC3", 4 => "VEC4", _ => "SCALAR" };
                w.WriteStartObject();
                w.WriteNumber("input", Accessor(sampler.Times, 5126, "SCALAR", null, minMax: true));
                w.WriteNumber("output", Accessor(sampler.Values, 5126, type, null));
                w.WriteString("interpolation", sampler.Interpolation switch
                {
                    Interpolation.Step => "STEP",
                    Interpolation.CubicSpline => "CUBICSPLINE",
                    _ => "LINEAR"
                });
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        w.WriteEndArray();
    }

    private void WriteCameras(Utf8JsonWriter w)
    {
        if (_cameras.Count == 0) return;
        w.WriteStartArray("cameras");
        foreach (var c in _cameras)
        {
            w.WriteStartObject();
            if (c.Name is { } name) w.WriteString("name", name);
            if (c.Projection == CameraProjection.Perspective)
            {
                w.WriteString("type", "perspective");
                w.WriteStartObject("perspective");
                w.WriteNumber("yfov", c.YFov);
                if (c.AspectRatio is { } aspect) w.WriteNumber("aspectRatio", aspect);
                w.WriteNumber("znear", c.ZNear);
                if (c.ZFar is { } far) w.WriteNumber("zfar", far);
            }
            else
            {
                w.WriteString("type", "orthographic");
                w.WriteStartObject("orthographic");
                w.WriteNumber("xmag", c.XMag);
                w.WriteNumber("ymag", c.YMag);
                w.WriteNumber("znear", c.ZNear);
                w.WriteNumber("zfar", c.ZFar ?? 1000);
            }
            w.WriteEndObject();
            w.WriteEndObject();
        }
        w.WriteEndArray();
    }

    // Inside the root "extensions" object (see WriteRootExtensions).
    private void WriteLights(Utf8JsonWriter w)
    {
        w.WriteStartObject(GltfExtensions.LightsPunctual);
        w.WriteStartArray("lights");
        foreach (var l in _lights)
        {
            w.WriteStartObject();
            if (l.Name is { } name) w.WriteString("name", name);
            w.WriteString("type", l.Kind.ToString().ToLowerInvariant());
            WriteArray(w, "color", [l.Color.X, l.Color.Y, l.Color.Z]);
            w.WriteNumber("intensity", l.Intensity);
            if (l.Range is { } range) w.WriteNumber("range", range);
            if (l.Kind == LightKind.Spot)
            {
                w.WriteStartObject("spot");
                w.WriteNumber("innerConeAngle", l.InnerConeAngle);
                w.WriteNumber("outerConeAngle", l.OuterConeAngle);
                w.WriteEndObject();
            }
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteEndObject();
    }
}

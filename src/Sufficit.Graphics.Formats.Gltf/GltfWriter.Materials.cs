using System.Numerics;
using System.Text.Json;
using Sufficit.Graphics.Animation;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.Formats.Gltf;

public sealed partial class GltfWriter
{
    private void WriteTextureInfo(Utf8JsonWriter w, string name, TextureReference? reference, string? scaleName = null)
    {
        if (reference is null) return;
        w.WriteStartObject(name);
        w.WriteNumber("index", _ids[reference.Texture]);
        if (reference.TexCoord != 0) w.WriteNumber("texCoord", reference.TexCoord);
        if (scaleName is not null && reference.Scale != 1) w.WriteNumber(scaleName, reference.Scale);
        if (reference.Transform is { } t)
        {
            w.WriteStartObject("extensions");
            w.WriteStartObject(GltfExtensions.TextureTransform);
            WriteArray(w, "offset", [t.Offset.X, t.Offset.Y]);
            w.WriteNumber("rotation", t.Rotation);
            WriteArray(w, "scale", [t.Scale.X, t.Scale.Y]);
            w.WriteEndObject();
            w.WriteEndObject();
        }
        w.WriteEndObject();
    }

    private void WriteMaterials(Utf8JsonWriter w)
    {
        if (_materials.Count == 0) return;
        w.WriteStartArray("materials");
        foreach (var m in _materials)
        {
            w.WriteStartObject();
            if (m.Name is { } name) w.WriteString("name", name);
            w.WriteStartObject("pbrMetallicRoughness");
            WriteArray(w, "baseColorFactor", [m.BaseColorFactor.X, m.BaseColorFactor.Y, m.BaseColorFactor.Z, m.BaseColorFactor.W]);
            w.WriteNumber("metallicFactor", m.MetallicFactor);
            w.WriteNumber("roughnessFactor", m.RoughnessFactor);
            WriteTextureInfo(w, "baseColorTexture", m.BaseColorTexture);
            WriteTextureInfo(w, "metallicRoughnessTexture", m.MetallicRoughnessTexture);
            w.WriteEndObject();
            WriteTextureInfo(w, "normalTexture", m.NormalTexture, "scale");
            WriteTextureInfo(w, "occlusionTexture", m.OcclusionTexture, "strength");
            WriteTextureInfo(w, "emissiveTexture", m.EmissiveTexture);
            if (m.EmissiveFactor != Vector3.Zero) WriteArray(w, "emissiveFactor", [m.EmissiveFactor.X, m.EmissiveFactor.Y, m.EmissiveFactor.Z]);
            if (m.AlphaMode != AlphaMode.Opaque) w.WriteString("alphaMode", m.AlphaMode == AlphaMode.Mask ? "MASK" : "BLEND");
            if (m.AlphaMode == AlphaMode.Mask && m.AlphaCutoff != .5f) w.WriteNumber("alphaCutoff", m.AlphaCutoff);
            if (m.DoubleSided) w.WriteBoolean("doubleSided", true);
            if (m.Unlit || m.EmissiveStrength != 1 || PbrExtensions(m).Any() || NeedsSpecularGlossiness(m))
            {
                w.WriteStartObject("extensions");
                WritePbrExtensions(w, m);
                if (m.Unlit) { w.WriteStartObject(GltfExtensions.MaterialsUnlit); w.WriteEndObject(); }
                if (m.EmissiveStrength != 1)
                {
                    w.WriteStartObject(GltfExtensions.EmissiveStrength);
                    w.WriteNumber("emissiveStrength", m.EmissiveStrength);
                    w.WriteEndObject();
                }
                w.WriteEndObject();
            }
            w.WriteEndObject();
        }
        w.WriteEndArray();
    }

    private void WriteTextures(Utf8JsonWriter w)
    {
        if (_textures.Count == 0) return;
        w.WriteStartArray("textures");
        foreach (var t in _textures)
        {
            w.WriteStartObject();
            if (t.Name is { } name) w.WriteString("name", name);
            w.WriteNumber("source", _ids[t.Image]);
            w.WriteNumber("sampler", _ids[t.Sampler]);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteStartArray("images");
        foreach (var image in _images)
        {
            w.WriteStartObject();
            if (image.Name is { } name) w.WriteString("name", name);
            if (image.Data.IsEmpty && image.Uri is { } uri) w.WriteString("uri", uri);
            else if (image.IsRaw)
            {
                // Raw texels (Image.FromPixels) have no file of their own: glTF gets a PNG.
                w.WriteNumber("bufferView", View(image.EncodePng(), null));
                w.WriteString("mimeType", "image/png");
            }
            else
            {
                w.WriteNumber("bufferView", View(image.Data.Span, null));
                w.WriteString("mimeType", image.MimeType);
            }
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteStartArray("samplers");
        foreach (var s in _samplers)
        {
            w.WriteStartObject();
            if (s.MagFilter != TextureFilter.Default) w.WriteNumber("magFilter", (int)s.MagFilter);
            if (s.MinFilter != TextureFilter.Default) w.WriteNumber("minFilter", (int)s.MinFilter);
            w.WriteNumber("wrapS", (int)s.WrapS);
            w.WriteNumber("wrapT", (int)s.WrapT);
            w.WriteEndObject();
        }
        w.WriteEndArray();
    }
}

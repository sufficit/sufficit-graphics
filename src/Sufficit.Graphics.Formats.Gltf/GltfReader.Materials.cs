using System.Numerics;
using System.Text.Json;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.Formats.Gltf;

public sealed partial class GltfReader
{
    private static Sampler ReadSampler(JsonElement element) => new()
    {
        MagFilter = (TextureFilter)Int(element, "magFilter", 0),
        MinFilter = (TextureFilter)Int(element, "minFilter", 0),
        WrapS = (TextureWrap)Int(element, "wrapS", (int)TextureWrap.Repeat),
        WrapT = (TextureWrap)Int(element, "wrapT", (int)TextureWrap.Repeat)
    };

    private Image ReadImage(JsonElement element, int index)
    {
        var image = new Image { Name = Name(element) };
        var mime = element.TryGetProperty("mimeType", out var m) ? m.GetString() : null;
        if (element.TryGetProperty("bufferView", out var view))
        {
            image.Data = _options.SkipImages ? default : BufferView(view.GetInt32(), out _).ToArray();
        }
        else if (element.TryGetProperty("uri", out var uri))
        {
            var value = uri.GetString()!;
            image.Uri = value.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ? null : value;
            if (!_options.SkipImages) image.Data = LoadUri(value) ?? ReadOnlyMemory<byte>.Empty;
            if (mime is null && value.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                var end = value.IndexOfAny([';', ',']);
                if (end > 5) mime = value[5..end];
            }
        }
        image.MimeType = mime ?? Image.DetectMimeType(image.Data.Span, image.Uri);
        image.Name ??= image.Uri is null ? $"image{index}" : Path.GetFileNameWithoutExtension(image.Uri);
        return image;
    }

    private Texture? ReadTexture(JsonElement element)
    {
        // Prefer formats the browser decodes; KTX2 is passed through for backends with a transcoder.
        var source = Extension(element, GltfExtensions.TextureWebp) is { } webp ? Index(webp, "source") : null;
        source ??= Index(element, "source");
        source ??= Extension(element, GltfExtensions.TextureBasisu) is { } basisu ? Index(basisu, "source") : null;
        if (source is null) return null;
        if (source < 0 || source >= _images.Length) throw new GltfException($"Reference images[{source}] does not exist.");
        var sampler = Index(element, "sampler");
        return new Texture
        {
            Name = Name(element),
            Image = _images[source.Value],
            Sampler = sampler is { } s && s >= 0 && s < _samplers.Length ? _samplers[s] : new Sampler()
        };
    }

    private TextureReference? ReadTextureInfo(JsonElement parent, string name, string scaleName = "scale")
    {
        if (!parent.TryGetProperty(name, out var info)) return null;
        var index = Required(info, "index").GetInt32();
        if (index < 0 || index >= _textures.Length) throw new GltfException($"Reference textures[{index}] does not exist.");
        if (_textures[index] is not { } texture) return null;
        var reference = new TextureReference { Texture = texture, TexCoord = Int(info, "texCoord", 0), Scale = Float(info, scaleName, 1) };
        if (Extension(info, GltfExtensions.TextureTransform) is { } transform)
        {
            var offset = Floats(transform, "offset", [0, 0]);
            var scale = Floats(transform, "scale", [1, 1]);
            reference.Transform = new TextureTransform(new Vector2(offset[0], offset[1]), Float(transform, "rotation", 0), new Vector2(scale[0], scale[1]));
            reference.TexCoord = Int(transform, "texCoord", reference.TexCoord);
        }
        return reference;
    }

    private Material ReadMaterial(JsonElement element)
    {
        var material = new Material { Name = Name(element) };
        if (element.TryGetProperty("pbrMetallicRoughness", out var pbr))
        {
            var color = Floats(pbr, "baseColorFactor", [1, 1, 1, 1]);
            material.BaseColorFactor = new Vector4(color[0], color[1], color[2], color[3]);
            material.MetallicFactor = Float(pbr, "metallicFactor", 1);
            material.RoughnessFactor = Float(pbr, "roughnessFactor", 1);
            material.BaseColorTexture = ReadTextureInfo(pbr, "baseColorTexture");
            material.MetallicRoughnessTexture = ReadTextureInfo(pbr, "metallicRoughnessTexture");
        }
        material.NormalTexture = ReadTextureInfo(element, "normalTexture");
        material.OcclusionTexture = ReadTextureInfo(element, "occlusionTexture", "strength");
        material.EmissiveTexture = ReadTextureInfo(element, "emissiveTexture");
        var emissive = Floats(element, "emissiveFactor", [0, 0, 0]);
        material.EmissiveFactor = new Vector3(emissive[0], emissive[1], emissive[2]);
        material.AlphaMode = (element.TryGetProperty("alphaMode", out var mode) ? mode.GetString() : null) switch
        {
            "MASK" => AlphaMode.Mask,
            "BLEND" => AlphaMode.Blend,
            _ => AlphaMode.Opaque
        };
        material.AlphaCutoff = Float(element, "alphaCutoff", .5f);
        material.DoubleSided = element.TryGetProperty("doubleSided", out var doubleSided) && doubleSided.GetBoolean();
        material.Unlit = Extension(element, GltfExtensions.MaterialsUnlit) is not null;
        if (Extension(element, GltfExtensions.EmissiveStrength) is { } strength)
            material.EmissiveStrength = Float(strength, "emissiveStrength", 1);
        ReadPbrExtensions(element, material);
        if (element.TryGetProperty("extensions", out var extensions))
            foreach (var extension in extensions.EnumerateObject())
                if (!GltfExtensions.Supported.Contains(extension.Name)) material.Extras[extension.Name] = extension.Value.GetRawText();
        return material;
    }
}

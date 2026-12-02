using System.Globalization;
using System.Numerics;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class SceneInspection
{
    /// <summary>Local translation, rotation (XYZ Euler angles in degrees), scale and the world position, as readouts.</summary>
    internal static (string Translation, string Rotation, string Scale, string World) Transform(Node node)
    {
        var world = node.WorldMatrix.Translation;
        return (Vector(node.Translation), Vector(EulerDegrees(node.Rotation)), Vector(node.Scale), Vector(world));
    }

    /// <summary>Rotation as X, Y, Z angles in degrees, applied in X, Y, Z order (as Blender shows them).</summary>
    internal static Vector3 EulerDegrees(Quaternion q)
    {
        q = Quaternion.Normalize(q);
        var sinX = 2 * (q.W * q.X + q.Y * q.Z);
        var cosX = 1 - 2 * (q.X * q.X + q.Y * q.Y);
        var sinY = Math.Clamp(2 * (q.W * q.Y - q.Z * q.X), -1f, 1f);
        var sinZ = 2 * (q.W * q.Z + q.X * q.Y);
        var cosZ = 1 - 2 * (q.Y * q.Y + q.Z * q.Z);
        const float degrees = 180 / MathF.PI;
        // Gimbal lock at ±90° about Y: X and Z turn about the same axis, so all of it is reported on Z.
        if (MathF.Abs(sinY) > .99999f) return new Vector3(0, MathF.CopySign(90, sinY), -2 * MathF.Sign(sinY) * MathF.Atan2(q.X, q.W) * degrees);
        return new Vector3(MathF.Atan2(sinX, cosX), MathF.Asin(sinY), MathF.Atan2(sinZ, cosZ)) * degrees;
    }

    /// <summary>Triangles, vertices, attributes and morph targets of a primitive, as one line.</summary>
    internal static string Primitive(MeshPrimitive p)
    {
        var triangles = p.Topology is PrimitiveTopology.Triangles or PrimitiveTopology.TriangleStrip or PrimitiveTopology.TriangleFan
            ? $"{Count(p.GetTriangleIndices().Length / 3)} triangles" : p.Topology.ToString().ToLowerInvariant();
        var attributes = new List<string>();
        if (p.Normals is not null) attributes.Add("normals");
        if (p.Tangents is not null) attributes.Add("tangents");
        for (var i = 0; i < p.TexCoords.Count; i++) attributes.Add($"uv{i}");
        if (p.Colors is not null) attributes.Add("colours");
        if (p.Joints is not null) attributes.Add("joints");
        var text = $"{triangles} · {Count(p.VertexCount)} vertices";
        if (attributes.Count > 0) text += " · " + string.Join(", ", attributes);
        if (p.Targets.Count > 0) text += $" · {p.Targets.Count} morph target{(p.Targets.Count == 1 ? "" : "s")}";
        return text;
    }

    /// <summary>The texture slots a material uses, with each texture's size and format.</summary>
    internal static IEnumerable<(string Slot, string Texture)> Textures(Material m)
    {
        (string, TextureReference?)[] slots =
        [
            ("base colour", m.BaseColorTexture), ("metallic-roughness", m.MetallicRoughnessTexture), ("normal", m.NormalTexture),
            ("occlusion", m.OcclusionTexture), ("emissive", m.EmissiveTexture), ("transmission", m.TransmissionTexture),
            ("thickness", m.ThicknessTexture), ("specular", m.SpecularTexture), ("specular colour", m.SpecularColorTexture),
            ("clear coat", m.ClearcoatTexture), ("clear coat roughness", m.ClearcoatRoughnessTexture),
            ("clear coat normal", m.ClearcoatNormalTexture), ("sheen colour", m.SheenColorTexture), ("sheen roughness", m.SheenRoughnessTexture),
            ("iridescence", m.IridescenceTexture), ("iridescence thickness", m.IridescenceThicknessTexture), ("anisotropy", m.AnisotropyTexture),
            ("glossiness", m.GlossinessTexture), ("diffuse transmission", m.DiffuseTransmissionTexture),
            ("diffuse transmission colour", m.DiffuseTransmissionColorTexture)
        ];
        foreach (var (slot, reference) in slots)
            if (reference is not null) yield return (slot, Texture(reference));
    }

    /// <summary>"1024×1024 image/png, uv0" read from the header (no decoding).</summary>
    internal static string Texture(TextureReference reference)
    {
        var image = reference.Texture.Image;
        var data = image.Data.Span;
        var size = image.IsRaw ? $"{image.Width}×{image.Height} "
            : TextureFootprint.TryReadKtx2Size(data, out var w, out var h) || TextureFootprint.TryReadSize(data, image.MimeType, out w, out h) ? $"{w}×{h} " : "";
        var name = reference.Texture.Name ?? image.Name;
        return $"{(name is null ? "" : name + ": ")}{size}{(image.IsRaw ? $"raw {image.PixelFormat}" : image.MimeType)}, uv{reference.TexCoord}";
    }

    /// <summary>A linear colour as a CSS colour (sRGB-encoded), for swatches.</summary>
    internal static string Css(Vector3 linear)
    {
        static int Encode(float c)
        {
            c = Math.Clamp(c, 0, 1);
            var srgb = c <= .0031308f ? c * 12.92f : 1.055f * MathF.Pow(c, 1 / 2.4f) - .055f;
            return (int)MathF.Round(srgb * 255);
        }
        return $"#{Encode(linear.X):x2}{Encode(linear.Y):x2}{Encode(linear.Z):x2}";
    }

    private static string Vector(Vector3 v) => string.Create(CultureInfo.InvariantCulture, $"{Clean(v.X):0.###}, {Clean(v.Y):0.###}, {Clean(v.Z):0.###}");

    // Rounded as shown, and never "-0" (adding +0 turns a negative zero positive).
    private static float Clean(float value) => MathF.Round(value, 3) + 0f;

    private static string Count(int n) => n.ToString("N0", CultureInfo.InvariantCulture);
}

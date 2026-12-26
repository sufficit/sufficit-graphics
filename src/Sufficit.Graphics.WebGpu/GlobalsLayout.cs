using System.Text;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// The one definition of the frame globals: the uniform block shared by every pass. The WGSL struct and the offsets
/// used by <see cref="FrameBuilder"/> are both derived from <see cref="Fields"/>, so they cannot drift apart. Every
/// field is a vec4f, a mat4x4f, or an array of them (all aligned to 16 bytes, so the block has no padding).
/// To add a field: append it to <see cref="Fields"/>, expose its offset below and write it in <c>WriteGlobals</c>.
/// </summary>
internal static class GlobalsLayout
{
    private const int Vec4 = 4, Mat4 = 16, LightWords = 16;

    // Name, WGSL type, size in 32-bit words, meaning. Order is the memory order.
    private static readonly (string Name, string Type, int Words, string Note)[] Fields =
    [
        ("viewProj", "mat4x4f", Mat4, ""),
        ("cameraPos", "vec4f", Vec4, ""),
        ("skyColor", "vec4f", Vec4, "hemispheric upper colour * intensity; w tone mapping (0 none, 1 Khronos PBR Neutral)"),
        ("groundColor", "vec4f", Vec4, "hemispheric lower colour * intensity"),
        ("params", "vec4f", Vec4, "x exposure, y 1/gamma, z directional light count, w cascade shadow light index"),
        ("shadowViewProj", "mat4x4f", Mat4, "first cascade (shadow passes read their own matrix, group 2)"),
        ("shadowParams", "vec4f", Vec4, "x depth bias, y cascade count, z texel size, w enabled"),
        ("lights", $"array<Light, {FrameBuilder.MaxLights}>", LightWords * FrameBuilder.MaxLights, "directional lights (point and spot lights are clustered)"),
        ("clear", "vec4f", Vec4, "display-space background colour"),
        ("ibl", "vec4f", Vec4, "x intensity, y specular mip count - 1, z enabled, w rotation around +Y"),
        ("sh", "array<vec4f, 9>", Vec4 * 9, "diffuse irradiance / π (SH9)"),
        ("inverseViewProj", "mat4x4f", Mat4, ""),
        ("wind", "vec4f", Vec4, "xyz direction * mean speed (m/s), w time (s)"),
        ("windParams", "vec4f", Vec4, "x gustiness, y gust frequency (Hz)"),
        ("weather", "vec4f", Vec4, "x rain 0..1, y wetness 0..1"),
        ("fog", "vec4f", Vec4, "rgb fog colour, w density at y = 0"),
        ("fogParams", "vec4f", Vec4, "x anisotropy, y height falloff (m), z resolution divisor of the fog pass (0: the output pass integrates the fog), w view depth in focus (m; 0 without depth of field)"),
        ("clipPlane", "vec4f", Vec4, "reflection pass: keep dot(n, p) + d >= 0 (zero vector disables)"),
        ("cascades", $"array<mat4x4f, {FrameBuilder.MaxCascades}>", Mat4 * FrameBuilder.MaxCascades, "light projection per shadow cascade"),
        ("cascadeInfo", $"array<vec4f, {FrameBuilder.MaxCascades}>", Vec4 * FrameBuilder.MaxCascades,
            "x far split (distance from the camera), y normal offset (m), z blend band (m)"),
        ("ao", "vec4f", Vec4, "ambient occlusion: x strength, y radius (m), z resolution divisor of the occlusion target, w samples per pixel (0: no occlusion pass)"),
        ("bloom", "vec4f", Vec4, "x intensity, y threshold (linear luminance), z knee (fraction of the threshold), w scatter"),
        ("pointShadowParams", "vec4f", Vec4, "x shadowed point lights, z texel (1 / face size), w texel width per metre from the light"),
        ("pointShadows", $"array<mat4x4f, {FrameBuilder.MaxPointShadows * 6}>", Mat4 * FrameBuilder.MaxPointShadows * 6,
            "six face projections per shadowed point light (+X, -X, +Y, -Y, +Z, -Z)"),
        ("spotShadowParams", "vec4f", Vec4, "x shadowed spot lights, z texel (1 / map size)"),
        ("spotShadows", $"array<mat4x4f, {FrameBuilder.MaxSpotShadows}>", Mat4 * FrameBuilder.MaxSpotShadows, "one projection per shadowed spot light"),
        ("localShadowBias", "vec4f", Vec4, "point and spot lights, in texels: x depth bias, y slope bias, z normal offset, w filter radius"),
        ("clusterParams", "vec4f", Vec4, "x tiles across, y tiles up, z depth slices, w local lights (see LightClusters)"),
        ("clusterDepth", "vec4f", Vec4, "x near edge of the first slice (m), y slices per unit of ln(depth / near), z clustered view (0: loop over every local light)"),
        ("debug", "vec4f", Vec4, "x debug view (DebugView, 0 none), y 1: the output pass shows the scene target as is (no tone mapping, fog, SSAO or bloom), 2: as an overdraw heat map; z sharpening 0..1, w depth of field 0..1"),
        ("sky", "array<vec4f, 6>", Vec4 * 6, "procedural sky (SkyState.Write): sun direction and cos radius, sun disc radiance and w drawn, moon direction and cos radius, moon radiance, x star radiance, celestial pole and sidereal angle"),
        ("pressParams", "vec4f", Vec4, "x ground presses, yz ground cover centre (world x, z), w 1 when it is set (0: the camera)"),
        ("presses", $"array<vec4f, {Effects.GroundPress.Max}>", Vec4 * Effects.GroundPress.Max, "GlobalsWriter.PackPress: xyz position, w load * 255 + heading in turns"),
    ];

    /// <summary>Offsets in 32-bit words from the start of the block.</summary>
    internal static readonly int ViewProj = Offset("viewProj"), CameraPos = Offset("cameraPos"), SkyColor = Offset("skyColor"),
        GroundColor = Offset("groundColor"), Params = Offset("params"), ShadowViewProj = Offset("shadowViewProj"),
        ShadowParams = Offset("shadowParams"), Lights = Offset("lights"), Clear = Offset("clear"), Ibl = Offset("ibl"), Sh = Offset("sh"),
        InverseViewProj = Offset("inverseViewProj"), Wind = Offset("wind"), WindParams = Offset("windParams"), Weather = Offset("weather"),
        Fog = Offset("fog"), FogParams = Offset("fogParams"), ClipPlane = Offset("clipPlane"), Cascades = Offset("cascades"),
        CascadeInfo = Offset("cascadeInfo"), Ao = Offset("ao"), Bloom = Offset("bloom"), PointShadowParams = Offset("pointShadowParams"),
        PointShadows = Offset("pointShadows"), SpotShadowParams = Offset("spotShadowParams"), SpotShadows = Offset("spotShadows"),
        LocalShadowBias = Offset("localShadowBias"), ClusterParams = Offset("clusterParams"), ClusterDepth = Offset("clusterDepth"),
        Debug = Offset("debug"), Sky = Offset("sky"), PressParams = Offset("pressParams"), Presses = Offset("presses");

    /// <summary>Size of one light in words (see the WGSL <c>Light</c> struct).</summary>
    internal const int Light = LightWords;

    /// <summary>Size of the whole block in 32-bit words.</summary>
    internal static readonly int Words = Fields.Sum(f => f.Words);

    /// <summary>The WGSL <c>Globals</c> struct, generated from <see cref="Fields"/>.</summary>
    internal static readonly string Wgsl = Declare();

    private static int Offset(string name)
    {
        var offset = 0;
        foreach (var field in Fields)
        {
            if (field.Name == name) return offset;
            offset += field.Words;
        }
        throw new ArgumentException($"Unknown globals field '{name}'.", nameof(name));
    }

    private static string Declare()
    {
        var text = new StringBuilder("struct Globals {\n");
        foreach (var (name, type, _, note) in Fields)
            text.Append("  ").Append(name).Append(": ").Append(type).Append(',').Append(note.Length > 0 ? " // " + note : "").Append('\n');
        return text.Append("};\n").ToString();
    }
}

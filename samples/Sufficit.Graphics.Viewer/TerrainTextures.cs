using System.Numerics;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.Viewer;

/// <summary>
/// Procedural, tileable textures for <see cref="TerrainDemo"/>: per layer a base colour with its height in alpha and a
/// normal map derived from that height, from periodic value noise (no downloaded assets).
/// </summary>
public static class TerrainTextures
{
    /// <summary>Texels per side of a layer texture.</summary>
    public const int Size = 128;

    /// <summary>
    /// Base colour (RGB around <paramref name="color"/>, height in alpha) and normal map of one layer, and the base colour's
    /// RGBA bytes (sRGB) for CPU composition.
    /// </summary>
    public static (Texture BaseColor, Texture Normal, byte[] Pixels) Layer(string name, Vector3 color, float contrast, int seed, float bumps)
    {
        var height = new float[Size * Size];
        for (var y = 0; y < Size; y++)
            for (var x = 0; x < Size; x++)
                height[y * Size + x] = Fractal(x, y, seed);
        var albedo = new byte[Size * Size * 4];
        var normal = new byte[Size * Size * 4];
        for (var y = 0; y < Size; y++)
            for (var x = 0; x < Size; x++)
            {
                var h = height[y * Size + x];
                var c = color * (1 + (h - .5f) * contrast);
                var i = (y * Size + x) * 4;
                (albedo[i], albedo[i + 1], albedo[i + 2], albedo[i + 3]) = (Srgb(c.X), Srgb(c.Y), Srgb(c.Z), (byte)(h * 255));
                // Central differences of the periodic height give a tangent-space normal (+Y of the image is -V).
                var dx = (height[y * Size + (x + 1) % Size] - height[y * Size + (x + Size - 1) % Size]) * bumps;
                var dy = (height[((y + 1) % Size) * Size + x] - height[((y + Size - 1) % Size) * Size + x]) * bumps;
                var n = Vector3.Normalize(new Vector3(-dx, dy, 1));
                (normal[i], normal[i + 1], normal[i + 2], normal[i + 3]) = (Byte(n.X * .5f + .5f), Byte(n.Y * .5f + .5f), Byte(n.Z * .5f + .5f), 255);
            }
        return (Wrap(Image.FromRgba(Size, Size, albedo, name)), Wrap(Image.FromRgba(Size, Size, normal, name + "-normal")), albedo);
    }

    private static Texture Wrap(Image image) => new() { Name = image.Name, Image = image };

    /// <summary>Periodic fractal value noise in [0, 1] (four octaves, period <see cref="Size"/>).</summary>
    public static float Fractal(int x, int y, int seed)
    {
        var (sum, amplitude, total) = (0f, 1f, 0f);
        for (var octave = 0; octave < 4; octave++)
        {
            var cells = 8 << octave;
            sum += Value(x * cells / (float)Size, y * cells / (float)Size, cells, seed + octave * 101) * amplitude;
            total += amplitude;
            amplitude *= .5f;
        }
        return sum / total;
    }

    private static float Value(float x, float y, int period, int seed)
    {
        var (x0, y0) = ((int)MathF.Floor(x), (int)MathF.Floor(y));
        var (fx, fy) = (Smooth(x - x0), Smooth(y - y0));
        float Corner(int cx, int cy) => Hash(((cx % period) + period) % period, ((cy % period) + period) % period, seed);
        var top = Lerp(Corner(x0, y0), Corner(x0 + 1, y0), fx);
        var bottom = Lerp(Corner(x0, y0 + 1), Corner(x0 + 1, y0 + 1), fx);
        return Lerp(top, bottom, fy);
    }

    private static float Hash(int x, int y, int seed)
    {
        var h = (uint)(x * 374761393 + y * 668265263 + seed * 982451653);
        h = (h ^ (h >> 13)) * 1274126177u;
        return (h ^ (h >> 16)) / (float)uint.MaxValue;
    }

    private static float Smooth(float t) => t * t * (3 - 2 * t);
    private static float Lerp(float a, float b, float t) => a + (b - a) * t;
    private static byte Byte(float v) => (byte)Math.Clamp(MathF.Round(v * 255), 0, 255);
    private static byte Srgb(float linear) =>
        Byte(linear <= .0031308f ? linear * 12.92f : 1.055f * MathF.Pow(Math.Clamp(linear, 0, 1), 1 / 2.4f) - .055f);

    /// <summary>Linear colour of an sRGB byte.</summary>
    public static float Linear(byte srgb)
    {
        var c = srgb / 255f;
        return c <= .04045f ? c / 12.92f : MathF.Pow((c + .055f) / 1.055f, 2.4f);
    }
}

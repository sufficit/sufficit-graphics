using System.Numerics;

namespace Sufficit.Graphics.Assets;

/// <summary>
/// Equirectangular, linear HDR environment (RGB floats, row-major from the top). Direction convention:
/// u = atan2(z, x) / 2π + 0.5, v = acos(y) / π; +Y is up.
/// </summary>
public sealed partial class EnvironmentMap
{
    /// <summary>Creates an environment from linear RGB data.</summary>
    public EnvironmentMap(int width, int height, float[] rgb)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (rgb.Length != width * height * 3) throw new ArgumentException("Expected width * height * 3 floats.", nameof(rgb));
        (Width, Height, Rgb) = (width, height, rgb);
    }

    /// <summary>Width in pixels (longitude).</summary>
    public int Width { get; }
    /// <summary>Height in pixels (latitude).</summary>
    public int Height { get; }
    /// <summary>Linear RGB radiance, three floats per pixel.</summary>
    public float[] Rgb { get; }
    /// <summary>Optional name.</summary>
    public string? Name { get; set; }
    /// <summary>
    /// Face size in texels of the prefiltered cube a renderer builds from this map (a power of two from 16 to 512), or null
    /// for the renderer's default (256). Smooth maps such as a procedural sky look the same at 128 and prefilter in a
    /// quarter of the time.
    /// </summary>
    public int? CubeSize { get; init; }

    /// <summary>Unit direction at the centre of pixel (x, y).</summary>
    public Vector3 Direction(int x, int y)
    {
        var phi = ((x + .5f) / Width - .5f) * 2 * MathF.PI;
        var theta = (y + .5f) / Height * MathF.PI;
        var (sinTheta, cosTheta) = MathF.SinCos(theta);
        return new Vector3(sinTheta * MathF.Cos(phi), cosTheta, sinTheta * MathF.Sin(phi));
    }

    /// <summary>Radiance of the pixel that contains <paramref name="direction"/> (nearest).</summary>
    public Vector3 Sample(Vector3 direction)
    {
        var d = Vector3.Normalize(direction);
        var u = MathF.Atan2(d.Z, d.X) / (2 * MathF.PI) + .5f;
        var v = MathF.Acos(Math.Clamp(d.Y, -1, 1)) / MathF.PI;
        var x = Math.Clamp((int)(u * Width), 0, Width - 1);
        var y = Math.Clamp((int)(v * Height), 0, Height - 1);
        var i = (y * Width + x) * 3;
        return new Vector3(Rgb[i], Rgb[i + 1], Rgb[i + 2]);
    }

    /// <summary>
    /// Diffuse irradiance as 9 spherical-harmonic coefficients, already convolved with the cosine lobe and
    /// divided by π, so <c>Σ c_i · Y_i(n)</c> is the outgoing radiance of a white Lambertian surface.
    /// </summary>
    public Vector3[] IrradianceSH9()
    {
        var sh = new Vector3[9];
        var weightSum = 0.0;
        Span<float> basis = stackalloc float[9];
        for (var y = 0; y < Height; y++)
        {
            var theta = (y + .5) / Height * Math.PI;
            // Solid angle of an equirectangular pixel.
            var solidAngle = (float)(2 * Math.PI / Width * Math.PI / Height * Math.Sin(theta));
            for (var x = 0; x < Width; x++)
            {
                var d = Direction(x, y);
                Basis(d, basis);
                var i = (y * Width + x) * 3;
                var radiance = new Vector3(Rgb[i], Rgb[i + 1], Rgb[i + 2]);
                for (var k = 0; k < 9; k++) sh[k] += radiance * (basis[k] * solidAngle);
                weightSum += solidAngle;
            }
        }
        // Normalise the quadrature to 4π, then apply the cosine-lobe convolution (Ramamoorthi & Hanrahan 2001)
        // and the 1/π of the Lambertian BRDF.
        var norm = (float)(4 * Math.PI / weightSum);
        float[] band = [MathF.PI, 2 * MathF.PI / 3, 2 * MathF.PI / 3, 2 * MathF.PI / 3, MathF.PI / 4, MathF.PI / 4, MathF.PI / 4, MathF.PI / 4, MathF.PI / 4];
        for (var k = 0; k < 9; k++) sh[k] *= norm * band[k] / MathF.PI;
        return sh;
    }

    /// <summary>Evaluates SH9 coefficients in direction <paramref name="n"/>.</summary>
    public static Vector3 EvaluateSH9(ReadOnlySpan<Vector3> sh, Vector3 n)
    {
        Span<float> basis = stackalloc float[9];
        Basis(Vector3.Normalize(n), basis);
        var result = Vector3.Zero;
        for (var k = 0; k < 9; k++) result += sh[k] * basis[k];
        return result;
    }

    /// <summary>Real SH basis, bands 0 to 2 (same order as the WGSL evaluation).</summary>
    public static void Basis(Vector3 d, Span<float> b)
    {
        b[0] = .282095f;
        b[1] = .488603f * d.Y;
        b[2] = .488603f * d.Z;
        b[3] = .488603f * d.X;
        b[4] = 1.092548f * d.X * d.Y;
        b[5] = 1.092548f * d.Y * d.Z;
        b[6] = .315392f * (3 * d.Z * d.Z - 1);
        b[7] = 1.092548f * d.X * d.Z;
        b[8] = .546274f * (d.X * d.X - d.Y * d.Y);
    }

    /// <summary>Halves the resolution with a box filter (useful before GPU upload).</summary>
    public EnvironmentMap Downsample()
    {
        if (Width < 2 || Height < 2) return this;
        var (w, h) = (Width / 2, Height / 2);
        var rgb = new float[w * h * 3];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                for (var c = 0; c < 3; c++)
                    rgb[(y * w + x) * 3 + c] = .25f * (Rgb[((2 * y) * Width + 2 * x) * 3 + c] + Rgb[((2 * y) * Width + 2 * x + 1) * 3 + c]
                        + Rgb[((2 * y + 1) * Width + 2 * x) * 3 + c] + Rgb[((2 * y + 1) * Width + 2 * x + 1) * 3 + c]);
        return new EnvironmentMap(w, h, rgb) { Name = Name, CubeSize = CubeSize };
    }
}

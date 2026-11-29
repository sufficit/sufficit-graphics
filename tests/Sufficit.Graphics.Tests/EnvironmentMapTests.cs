using System.Text;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.Tests;

public class EnvironmentMapTests
{
    private static EnvironmentMap Fill(int w, int h, Func<Vector3, float> radiance)
    {
        var rgb = new float[w * h * 3];
        var map = new EnvironmentMap(w, h, rgb);
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var v = radiance(map.Direction(x, y));
                rgb[(y * w + x) * 3] = rgb[(y * w + x) * 3 + 1] = rgb[(y * w + x) * 3 + 2] = v;
            }
        return map;
    }

    [Fact]
    public void UniformEnvironmentGivesItsRadianceOnAWhiteLambertian()
    {
        var sh = Fill(128, 64, _ => 2).IrradianceSH9();
        foreach (var n in new[] { Vector3.UnitY, -Vector3.UnitY, Vector3.UnitX, Vector3.Normalize(new Vector3(1, 1, 1)) })
            Assert.Equal(2, EnvironmentMap.EvaluateSH9(sh, n).X, 2);
    }

    [Fact]
    public void UpperHemisphereLightMatchesTheAnalyticIrradiance()
    {
        // Radiance 1 above the horizon: E/π is 1 facing up, 1/2 sideways and 0 facing down.
        var sh = Fill(256, 128, d => d.Y > 0 ? 1 : 0).IrradianceSH9();
        Assert.Equal(1, EnvironmentMap.EvaluateSH9(sh, Vector3.UnitY).X, 1);
        Assert.Equal(.5f, EnvironmentMap.EvaluateSH9(sh, Vector3.UnitX).X, 1);
        Assert.InRange(EnvironmentMap.EvaluateSH9(sh, -Vector3.UnitY).X, -.1f, .1f);
    }

    [Fact]
    public void DirectionAndSampleAgree()
    {
        var map = Fill(64, 32, d => d.Z > .9f ? 5 : 0);
        Assert.Equal(5, map.Sample(Vector3.UnitZ).X);
        Assert.Equal(0, map.Sample(-Vector3.UnitZ).X);
        Assert.Equal(32, map.Downsample().Width);
    }

    [Fact]
    public void NeutralStudioIsBrighterAboveAndHasSoftboxes()
    {
        var map = EnvironmentMap.Neutral(256, 128);
        var sh = map.IrradianceSH9();
        Assert.True(EnvironmentMap.EvaluateSH9(sh, Vector3.UnitY).X > EnvironmentMap.EvaluateSH9(sh, -Vector3.UnitY).X * 2);
        Assert.True(map.Sample(new Vector3(0, 1, .15f)).X > 2.5f);
        Assert.InRange(EnvironmentMap.EvaluateSH9(sh, Vector3.UnitY).X, 1, 1.6f);
        Assert.Equal(map.Sample(Vector3.UnitX).X, map.Sample(Vector3.UnitX).Z);
    }

    [Fact]
    public void DecodesFlatAndRunLengthRadianceFiles()
    {
        var header = Encoding.ASCII.GetBytes("#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y 1 +X 2\n");
        // The second pixel is black with a non-zero exponent, as gegl writes it (spot1Lux.hdr): it must stay black.
        byte[] flat = [.. header, 128, 64, 32, 129, 0, 0, 0, 143];
        var map = EnvironmentMap.FromRadianceHdr(flat);
        Assert.Equal(1f, map.Rgb[0], 3);
        Assert.Equal(.5f, map.Rgb[1], 3);
        Assert.All(map.Rgb[3..], value => Assert.Equal(0, value));

        // Width 8, new-style RLE: each channel is one run of 8 identical bytes.
        var rle = new List<byte>(Encoding.ASCII.GetBytes("#?RADIANCE\n\n-Y 1 +X 8\n")) { 2, 2, 0, 8 };
        foreach (var value in new byte[] { 128, 128, 128, 130 }) { rle.Add(128 + 8); rle.Add(value); }
        var wide = EnvironmentMap.FromRadianceHdr(rle.ToArray());
        Assert.Equal(8, wide.Width);
        Assert.All(Enumerable.Range(0, 8), x => Assert.Equal(128f / 64, wide.Rgb[x * 3], 3));
        Assert.Throws<FormatException>(() => EnvironmentMap.FromRadianceHdr("P6 1 1"u8));
    }
}

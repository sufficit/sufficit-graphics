using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

public class BrdfLutTests
{
    [Fact]
    public void SmoothSurfaceFacingTheViewerReflectsF0()
    {
        var (a, b) = BrdfLut.Integrate(1, .02f, 512);
        Assert.Equal(1, a, 1);
        Assert.Equal(0, b, 1);
    }

    [Fact]
    public void EnergyIsBoundedAndRoughGrazingLoses()
    {
        var lut = BrdfLut.Generate(16, 128);
        for (var i = 0; i < lut.Length; i += 2) Assert.InRange(lut[i] + lut[i + 1], 0, 1.02f);
        // Single scattering loses energy as roughness grows (the reason for multiple-scattering compensation).
        var smooth = BrdfLut.Integrate(.5f, .1f, 256);
        var rough = BrdfLut.Integrate(.5f, 1f, 256);
        Assert.True(rough.A + rough.B < smooth.A + smooth.B);
    }

    [Fact]
    public void HalfPackingRoundTrips()
    {
        var bytes = BrdfLut.ToHalf([1, .5f, 2], 3, 4);
        Assert.Equal(8, bytes.Length);
        Assert.Equal((Half)1, BitConverter.UInt16BitsToHalf(BitConverter.ToUInt16(bytes, 6)));
        Assert.Equal((Half).5f, BitConverter.UInt16BitsToHalf(BitConverter.ToUInt16(bytes, 2)));
    }
}

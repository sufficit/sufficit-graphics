using System.Runtime.InteropServices;
using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;

namespace Sufficit.Graphics.Tests;

// C13c: the parts of the native executor that need no GPU (packet layout, enum mapping, PNG and image metric).
public class NativePacketTests
{
    private static byte[] Packet(Scene scene, SceneLighting? lighting = null, bool full = false)
    {
        var camera = new OrbitCamera { Radius = 9, Beta = 1.15f };
        return new FrameBuilder(scene, new GpuResources(scene, scene.Water), scene).Build(camera, 1.4f, lighting ?? new SceneLighting(), full);
    }

    [Fact]
    public void LayoutCoversThePacketExactly()
    {
        foreach (var packet in new[] { Packet(NativeTestScenes.Box()), Packet(NativeTestScenes.Everything()), Packet(NativeTestScenes.Everything(), full: true),
            Packet(NativeTestScenes.Everything(), new SceneLighting { Shadows = false, Bloom = 0 }) })
        {
            var layout = new PacketLayout(MemoryMarshal.Cast<byte, uint>(packet));
            Assert.Equal(packet.Length, layout.Length);
            // Same offsets as the test reader, which follows the JavaScript executor.
            var reader = new PacketReader(packet);
            Assert.Equal(reader.DrawsOffset * 4, layout.DrawOffset);
            Assert.Equal(reader.WeightsOffset * 4, layout.WeightOffset);
            Assert.Equal(reader.ShadowPasses, layout.Passes);
            Assert.Equal(reader.ShadowCountsOffset * 4, layout.ShadowOffset);
            Assert.Equal(reader.LocalLightsOffset * 4, layout.LightOffset);
            Assert.Equal(reader.ClustersOffset * 4, layout.ClusterOffset);
            Assert.Equal(reader.TintOffset * 4, layout.TintOffset);
            Assert.Equal(reader.Length * 4, layout.Length);
        }
    }

    [Fact]
    public void LayoutReadsEverySection()
    {
        var packet = Packet(NativeTestScenes.Everything());
        var layout = new PacketLayout(MemoryMarshal.Cast<byte, uint>(packet));
        Assert.Equal(FrameBuilder.HeaderWords, layout.Header);
        Assert.Equal(FrameBuilder.GlobalWords, layout.Globals);
        Assert.Equal(FrameBuilder.ObjectWords, layout.ObjectSize);
        Assert.True(layout.Mirrored);                     // the water reflects
        Assert.Equal(1, layout.Waters);
        Assert.True(layout.OpaqueCopy);                   // the glass refracts a copy of the opaque scene
        Assert.True(layout.Split);
        Assert.True(layout.Draws > layout.OpaqueDraws);   // blended and transmissive draws follow the opaque ones
        Assert.Equal(6, layout.PointFaces);               // one shadowed lantern
        Assert.Equal(1, layout.Spots);                    // and one shadowed spot light
        Assert.True(layout.LocalLights >= 2 && layout.LightSize == 16 && layout.ClusterWords > 0);   // clustered local lights
        Assert.Equal(layout.Cascades + 7, layout.Passes);
        Assert.True(layout.Cascades > 0);
        Assert.True(layout.RainDrops > 0);
        Assert.Equal(6, layout.BloomMips);
        Assert.True(layout.Runs > 0 && layout.Objects > 0);
        Assert.True(layout.TintLayers > 0 && layout.TintDraws > 0);   // the glass casts a coloured shadow
        Assert.Equal(FrameBuilder.TintPassWords, layout.TintPassSize);
        Assert.Equal(FrameBuilder.TintTableWords, layout.TintTableSize);
    }

    [Fact]
    public void LayoutRejectsATruncatedPacket()
    {
        var packet = Packet(NativeTestScenes.Box());
        Assert.Throws<ArgumentException>(() => new PacketLayout(MemoryMarshal.Cast<byte, uint>(packet.AsSpan(0, 40))));
    }

    [Fact]
    public void EnumsCoverWhatCSharpSends()
    {
        Assert.Equal(WebGpuSharp.TextureFormat.Depth32Float, GpuEnums.TextureFormatOf(FrameBuilder.DepthFormat));
        Assert.Equal(WebGpuSharp.CompareFunction.Greater, GpuEnums.CompareOf(FrameBuilder.DepthCompare));
        var topologies = Enum.GetValues<PrimitiveTopology>().Select(t => GpuEnums.TopologyOf(VertexStreams.Topology(t))).Distinct().Count();
        Assert.Equal(4, topologies);                      // points, lines, line strips, triangles (strips and fans are expanded)
        Assert.Equal(WebGpuSharp.AddressMode.ClampToEdge, GpuEnums.WrapOf(33071));
        Assert.Equal(WebGpuSharp.AddressMode.MirrorRepeat, GpuEnums.WrapOf(33648));
        Assert.Equal(WebGpuSharp.AddressMode.Repeat, GpuEnums.WrapOf(10497));
    }

    [Fact]
    public void PngRoundTripsAndTheMetricMatchesTheVisualTests()
    {
        var pixels = new byte[5 * 3 * 4];
        for (var i = 0; i < pixels.Length; i++) pixels[i] = (byte)(i * 7);
        var image = new RenderedImage(5, 3, pixels);
        var decoded = RenderedImage.Decode(image.EncodePng());
        Assert.Equal(pixels, decoded.Rgba);
        Assert.Equal(new ImageComparison(0, 0, 24), image.Compare(decoded));

        var shifted = (byte[])pixels.Clone();
        shifted[0] = (byte)(shifted[0] + 30);             // one pixel, red off by 30: mean 10 over 15 pixels
        var comparison = image.Compare(new RenderedImage(5, 3, shifted));
        Assert.Equal(10.0 / 15, comparison.MeanDifference, 6);
        Assert.Equal(1.0 / 15, comparison.OffShare, 6);
    }
}

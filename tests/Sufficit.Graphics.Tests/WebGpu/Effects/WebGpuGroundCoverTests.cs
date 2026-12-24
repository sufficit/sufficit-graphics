using Sufficit.Graphics.Assets;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

public class WebGpuGroundCoverTests
{
    [Fact]
    public void TheCentreReachesTheGlobalsAndTheRangeReachesTheObject()
    {
        var scene = TestScenes.Forest(1);
        foreach (var p in scene.Traverse().SelectMany(n => n.Mesh!.Primitives))
            (p.Material!.GroundCoverRange, p.Material.GroundCoverDepth) = (20, .5f);
        scene.GroundCoverCenter = new(3, 1, -4);
        var camera = new OrbitCamera { Target = new(0, 2, 0), Radius = 12 };
        var packet = new PacketReader(new FrameBuilder(scene, new GpuResources(scene)).Build(camera, 1, new SceneLighting { Shadows = false }));
        var g = FrameBuilder.HeaderWords + GlobalsLayout.PressParams;
        Assert.Equal(3, packet.Words[g + 1]);
        Assert.Equal(-4, packet.Words[g + 2]);
        Assert.Equal(1, packet.Words[g + 3]);
        Assert.Equal(0x38004D00u, BitConverter.SingleToUInt32Bits(packet.Words[packet.Updated[0] + 39]));
    }

    [Theory]
    [InlineData(0, .5f)]
    [InlineData(20, 0)]
    public void CoverIsOffWithoutARangeAndADepth(float range, float depth) =>
        Assert.Equal(0u, ObjectSlots.PackCover(new Material { GroundCoverRange = range, GroundCoverDepth = depth }));

    [Fact]
    public void AnInnerRangeReplacesTheDepthAndIsNegated() =>
        Assert.Equal(0xC5804D00u, ObjectSlots.PackCover(new Material { GroundCoverRange = 20, GroundCoverDepth = .5f, GroundCoverInnerRange = 5.5f }));

    [Fact]
    public void AStartReplacesTheInnerRangeAndNegatesTheRange() =>
        Assert.Equal(0x4D00CD00u, ObjectSlots.PackCover(new Material { GroundCoverRange = 20, GroundCoverInnerRange = 5.5f, GroundCoverStart = 20 }));

    [Fact]
    public void AStartNeedsARange() =>
        Assert.Equal(0u, ObjectSlots.PackCover(new Material { GroundCoverStart = 20 }));

    [Fact]
    public void AnInnerRangeNeedsARange() =>
        Assert.Equal(0u, ObjectSlots.PackCover(new Material { GroundCoverInnerRange = 5.5f }));
}

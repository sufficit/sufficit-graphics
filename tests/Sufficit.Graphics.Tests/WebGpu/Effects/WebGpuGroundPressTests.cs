using Sufficit.Graphics.Effects;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

public class WebGpuGroundPressTests
{
    [Fact]
    public void PressesReachTheGlobalsAndTheResponseReachesTheObject()
    {
        var scene = TestScenes.Forest(1);
        foreach (var p in scene.Traverse().SelectMany(n => n.Mesh!.Primitives)) p.Material!.PressResponse = .88f;
        for (var i = 0; i < GroundPress.Max + 3; i++) scene.Presses.Add(new(new(i, 1, 2), MathF.PI / 2, 1));
        var camera = new OrbitCamera { Target = new(0, 2, 0), Radius = 12 };
        var packet = new PacketReader(new FrameBuilder(scene, new GpuResources(scene)).Build(camera, 1, new SceneLighting { Shadows = false }));
        var words = packet.Words;
        var g = FrameBuilder.HeaderWords;
        Assert.Equal(GroundPress.Max, words[g + GlobalsLayout.PressParams]);
        Assert.Equal(1, words[g + GlobalsLayout.Presses + 4]);
        Assert.Equal(255.25f, words[g + GlobalsLayout.Presses + 7], 3);
        Assert.Equal(.88f, words[packet.Updated[0] + 38]);
    }

    [Theory]
    [InlineData(0, 1, 255)]
    [InlineData(-MathF.PI / 2, .5f, 128.75f)]
    [InlineData(MathF.Tau * 2, 2, 255)]
    public void PackKeepsLoadAndHeadingApart(float heading, float load, float expected) =>
        Assert.Equal(expected, GlobalsWriter.PackPress(new(default, heading, load)).W, 2);
}

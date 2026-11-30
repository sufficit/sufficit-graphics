using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

// C18 T4: the debug view is one globals word, decided in C#, and the shaders handle every value.
public class DebugViewTests
{
    [Theory]
    [InlineData(DebugView.None, 0, 0)]
    [InlineData(DebugView.BaseColor, 1, 1)]
    [InlineData(DebugView.ShadingNormal, 7, 1)]
    [InlineData(DebugView.DirectOnly, 13, 0)]
    [InlineData(DebugView.IblOnly, 14, 0)]
    [InlineData(DebugView.LightClusters, 16, 1)]
    public void TheViewIsOneGlobalsWordWithItsOutputMode(DebugView view, int value, int raw)
    {
        var scene = TestScenes.Box();
        var packet = new PacketReader(new FrameBuilder(scene, new GpuResources(scene)).Build(new OrbitCamera(), 1, new SceneLighting { DebugView = view }));
        var at = FrameBuilder.HeaderWords + GlobalsLayout.Debug;
        Assert.Equal((value, raw), ((int)packet.Words[at], (int)packet.Words[at + 1]));
    }

    [Fact]
    public void EveryViewHasABranchInTheSceneShader()
    {
        // Channel views are cases of debugChannel; the two lighting views return inside the lit branch.
        var scene = WgslShaders.Scene;
        foreach (var view in Enum.GetValues<DebugView>())
        {
            var value = (int)view;
            if (view is DebugView.None) continue;
            Assert.True(view is DebugView.DirectOnly or DebugView.IblOnly
                ? scene.Contains($"if (view == {value}u)", StringComparison.Ordinal)
                : scene.Contains($"case {value}u:", StringComparison.Ordinal), $"{view} ({value}) has no branch");
        }
        Assert.Contains("g.debug.y > 0.5", WgslShaders.Output(false), StringComparison.Ordinal);
    }
}

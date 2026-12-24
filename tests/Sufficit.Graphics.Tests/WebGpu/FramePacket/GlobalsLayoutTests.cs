using System.Text.RegularExpressions;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

/// <summary>The WGSL globals struct and the C# offsets come from one table; these tests pin the wire format.</summary>
public class GlobalsLayoutTests
{
    [Fact]
    public void OffsetsMatchTheDocumentedWireFormat()
    {
        Assert.Equal(0, GlobalsLayout.ViewProj);
        Assert.Equal(16, GlobalsLayout.CameraPos);
        Assert.Equal(28, GlobalsLayout.Params);
        Assert.Equal(32, GlobalsLayout.ShadowViewProj);
        Assert.Equal(52, GlobalsLayout.Lights);
        Assert.Equal(180, GlobalsLayout.Clear);
        Assert.Equal(188, GlobalsLayout.Sh);
        Assert.Equal(224, GlobalsLayout.InverseViewProj);
        Assert.Equal(260, GlobalsLayout.ClipPlane);
        Assert.Equal(264, GlobalsLayout.Cascades);
        Assert.Equal(328, GlobalsLayout.CascadeInfo);
        Assert.Equal(352, GlobalsLayout.PointShadowParams);
        Assert.Equal(356, GlobalsLayout.PointShadows);
        Assert.Equal(740, GlobalsLayout.SpotShadowParams);
        Assert.Equal(744, GlobalsLayout.SpotShadows);
        Assert.Equal(872, GlobalsLayout.LocalShadowBias);
        Assert.Equal(876, GlobalsLayout.ClusterParams);
        Assert.Equal(880, GlobalsLayout.ClusterDepth);
        Assert.Equal(884, GlobalsLayout.Debug);
        Assert.Equal(888, GlobalsLayout.Sky);
        Assert.Equal(912, GlobalsLayout.PressParams);
        Assert.Equal(916, GlobalsLayout.Presses);
        Assert.Equal(1012, GlobalsLayout.Words);
        Assert.True(GlobalsLayout.Words * 4 <= 4096); // the executors' initial uniform buffer
        Assert.Equal(GlobalsLayout.Words, FrameBuilder.GlobalWords);
    }

    [Fact]
    public void TheGeneratedStructSizesItsArraysFromTheBuilderLimits()
    {
        var wgsl = GlobalsLayout.Wgsl;
        Assert.StartsWith("struct Globals {", wgsl);
        Assert.Contains($"lights: array<Light, {FrameBuilder.MaxLights}>,", wgsl);
        Assert.Contains($"cascades: array<mat4x4f, {FrameBuilder.MaxCascades}>,", wgsl);
        Assert.Contains($"pointShadows: array<mat4x4f, {FrameBuilder.MaxPointShadows * 6}>,", wgsl);
        Assert.Contains($"spotShadows: array<mat4x4f, {FrameBuilder.MaxSpotShadows}>,", wgsl);
    }

    [Fact]
    public void EveryShaderThatReadsTheGlobalsDeclaresTheGeneratedStructOnce()
    {
        foreach (var shader in new[] { WgslShaders.Scene, WgslShaders.Water(false), WgslShaders.Rain, WgslShaders.Output(true), WgslShaders.Bloom })
        {
            Assert.Single(Regex.Matches(shader, @"struct Globals \{"));
            Assert.Contains(GlobalsLayout.Wgsl, shader);
            // Every field a shader reads exists in the generated struct.
            foreach (Match use in Regex.Matches(shader, @"\bg\.([A-Za-z]+)"))
                Assert.Contains($"  {use.Groups[1].Value}: ", GlobalsLayout.Wgsl);
        }
    }
}

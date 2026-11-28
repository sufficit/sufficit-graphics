using System.Runtime.InteropServices;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

public class WebGpuWindTests
{
    [Fact]
    public void PlantPartsShareTheBendAndWeatherReachesTheGlobals()
    {
        var scene = FrameBenchmarkTests.Forest(1);
        scene.Materials.AddRange(scene.Traverse().SelectMany(n => n.Mesh!.Primitives).Select(p => p.Material!).Distinct());
        foreach (var p in scene.Traverse().SelectMany(n => n.Mesh!.Primitives)) p.Material!.WindResponse = p.Material.Name == "leaves" ? 1 : .2f;
        scene.Weather.Wind.Speed = 7;
        scene.Weather.Rain = .5f;
        scene.Weather.Time = 12;
        var camera = new OrbitCamera { Target = new(0, 2, 0), Radius = 12 };
        var words = MemoryMarshal.Cast<byte, float>(new FrameBuilder(scene, new GpuResources(scene)).Build(camera, 1, new SceneLighting { Shadows = false })).ToArray();
        var objects = FrameBuilder.HeaderWords + FrameBuilder.GlobalWords;
        var a = objects + 40;
        var b = objects + FrameBuilder.ObjectWords + 40;
        Assert.Equal(1, words[a]);                   // trunk bends with the crown's response
        Assert.Equal(words[a], words[b]);
        Assert.Equal(words[a + 1], words[b + 1]);    // same base
        Assert.Equal(words[a + 2], words[b + 2]);    // same reference height
        Assert.NotEqual(words[a + 3], words[b + 3]); // own flutter
        Assert.InRange(words[a + 2], 3, 4);          // trunk base to crown top
        var g = FrameBuilder.HeaderWords;
        Assert.Equal(7, new Vector3(words[g + 240], words[g + 241], words[g + 242]).Length(), 3);
        Assert.Equal(12, words[g + 243]);
        Assert.Equal(.5f, words[g + 248]);
        Assert.Equal(0, words[g + 260 + 3]);        // clip plane disabled in the main pass
        Assert.Equal(6000u, BitConverter.SingleToUInt32Bits(words[16]));   // rain 0.5 -> 6,000 drops in the header
        Assert.Equal(6000, words[g + 250]);
        Assert.Equal(12000u, FrameBuilder.RainDrops(3));
        var block = MemoryMarshal.Cast<byte, float>(MaterialBlock.Build(new Assets.Material { Porosity = .7f })).ToArray();
        Assert.Equal(.7f, block[29]);
    }
}

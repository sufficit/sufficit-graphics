using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C18 T13 on the GPU: the wireframe view draws triangle edges from barycentric corners, the overdraw view counts the
// surfaces behind each pixel, and switching back reloads the normal resources.
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeWireframeOverdrawTests(ITestOutputHelper output)
{
    [SkippableFact]
    public void WireframeShowsEdgesOverGreyFacesAndSwitchesBack()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { Ground = false, SampleCount = 1 });
        renderer.Load(TestScenes.Box());
        (renderer.Camera.Alpha, renderer.Camera.Beta) = (.7f, 1.1f);
        var lit = renderer.Render(96, 96);
        renderer.Lighting.DebugView = DebugView.Wireframe;
        var wire = renderer.Render(96, 96);
        var (edges, grey) = (0, 0);
        for (var i = 0; i < wire.Rgba.Length; i += 4)
        {
            var (r, g, b) = (wire.Rgba[i], wire.Rgba[i + 1], wire.Rgba[i + 2]);
            if (r > 200 && g > 140 && b < 120) edges++;
            else if (r > 20 && Math.Abs(r - g) < 6 && Math.Abs(g - b) < 6) grey++;
        }
        output.WriteLine($"edge pixels {edges}, grey face pixels {grey}");
        // A box seen from above a corner: three faces of two triangles each, so edges and diagonals over grey faces.
        Assert.True(edges > 100, $"{edges} edge pixels");
        Assert.True(grey > edges, $"{grey} grey pixels");
        renderer.Lighting.DebugView = DebugView.None;
        var again = renderer.Render(96, 96);
        var difference = lit.Compare(again);
        output.WriteLine($"lit before and after: mean {difference.MeanDifference:0.00}");
        Assert.Equal(0, difference.MeanDifference, 2);
        Assert.Empty(renderer.Diagnostics);
    }

    [SkippableFact]
    public void OverdrawCountsHiddenSurfaces()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { Ground = false, SampleCount = 1 });
        var scene = TestScenes.Box();
        renderer.Load(scene);
        (renderer.Camera.Alpha, renderer.Camera.Beta) = (MathF.PI / 2, MathF.PI / 2);
        renderer.Lighting.DebugView = DebugView.Overdraw;
        byte[] Centre()
        {
            var image = renderer.Render(64, 64);
            var at = (32 * 64 + 32) * 4;
            return image.Rgba[at..(at + 3)];
        }
        var one = Centre();
        // A second box straight behind the first: hidden, but shaded, so the count at the centre goes from one to two.
        scene.Add(new Node("behind") { Translation = new(0, 0, -3), Mesh = MeshBuilder.ToMesh("behind", MeshBuilder.Box(Vector3.One)) });
        var two = Centre();
        output.WriteLine($"one surface {string.Join(",", one)}, two surfaces {string.Join(",", two)}");
        // The heat ramp: one is dark blue (26, 26, 134), two is brighter blue with a little green.
        Assert.True(one[2] > one[0] + 60 && one[2] > one[1] + 60);
        Assert.True(two[2] > one[2] + 40, "the second surface raises the count");
        Assert.True(two[1] > one[1]);
        Assert.Empty(renderer.Diagnostics);
    }
}

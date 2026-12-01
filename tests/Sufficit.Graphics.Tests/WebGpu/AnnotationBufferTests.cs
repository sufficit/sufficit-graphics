using System.Text.Json;
using Sufficit.Graphics.Viewer;
using Sufficit.Graphics.WebGpu;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C28: name labels for a renderer in a worker. C# packs the placements (and a version of the name list) that the
// executor posts to the page; the page rebuilds its labels when the version changes and moves them with the placements.
public class AnnotationBufferTests(ITestOutputHelper output)
{
    private static readonly OrbitCamera Camera = new() { Target = new(0, 1, 0), Radius = 25, Beta = 1.1f, Far = 500 };
    private static Matrix4x4 Projection => Camera.Projection(1.5f);

    [Fact]
    public void PlacementsFollowEachCharacterAndEndWithTheVersion()
    {
        var demo = new CrowdDemo(40, names: true);
        var buffer = new AnnotationBuffer();
        var data = buffer.Layout(new AnnotationLayout(), demo.Scene, Camera.View, Projection);
        Assert.Equal(1 + 40 * AnnotationBuffer.Words + 1, data.Count);
        Assert.Equal(40, data[0]);
        Assert.Equal(AnnotationBuffer.Version(demo.Scene), data[^1]);
        Assert.NotEqual(0, data[^1]);
        var viewProjection = Camera.View * Projection;
        for (var c = 0; c < 40; c++)
        {
            // The label sits 1.95 m above its character, wherever the character walked.
            var anchor = demo.Crowd!.Levels[0].Node.Instances!.Translation(c) + new Vector3(0, 1.95f, 0);
            var clip = Vector4.Transform(new Vector4(anchor, 1), viewProjection);
            Assert.Equal((clip.X / clip.W + 1) / 2, data[1 + c * 4], 4);
            Assert.Equal((1 - clip.Y / clip.W) / 2, data[2 + c * 4], 4);
            Assert.Equal(clip.W, data[3 + c * 4], 3);
        }
        Assert.Equal(["#0", "#1", "#2"], JsonSerializer.Deserialize<string[]>(AnnotationBuffer.Names(demo.Scene))![..3]);
    }

    [Fact]
    public void TheVersionChangesOnlyWithTheList()
    {
        var demo = new CrowdDemo(5, names: true);
        var version = AnnotationBuffer.Version(demo.Scene);
        demo.Update(.5, Camera.Position, Camera.View * Projection);    // walking moves placements, not the version
        Assert.Equal(version, AnnotationBuffer.Version(demo.Scene));
        demo.Scene.Annotations[2].Name = "Ana";
        var renamed = AnnotationBuffer.Version(demo.Scene);
        Assert.NotEqual(version, renamed);
        Assert.Contains("\"Ana\"", AnnotationBuffer.Names(demo.Scene));
        demo.Scene.Annotations.RemoveAt(4);
        Assert.NotEqual(renamed, AnnotationBuffer.Version(demo.Scene));
        demo.Scene.Annotations.Clear();
        Assert.Equal(0, AnnotationBuffer.Version(demo.Scene));
        Assert.Equal([0d, 0d], new AnnotationBuffer().Layout(new AnnotationLayout(), demo.Scene, Camera.View, Projection).ToArray());
        Assert.Equal("[]", AnnotationBuffer.Names(demo.Scene));
    }

    [Fact]
    public void SteadyLabelFramesAllocateNothing()
    {
        var demo = new CrowdDemo(300, names: true);
        var (buffer, layout) = (new AnnotationBuffer(), new AnnotationLayout());
        var viewProjection = Camera.View * Projection;
        for (var i = 0; i < 5; i++) { demo.Update(.016, Camera.Position, viewProjection); buffer.Layout(layout, demo.Scene, Camera.View, Projection); }
        var least = long.MaxValue;
        for (var round = 0; round < 3; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 20; i++) { demo.Update(.016, Camera.Position, viewProjection); buffer.Layout(layout, demo.Scene, Camera.View, Projection); }
            least = Math.Min(least, (GC.GetAllocatedBytesForCurrentThread() - before) / 20);
        }
        output.WriteLine($"300 walking characters with labels: {least} bytes per frame");
        Assert.Equal(0, least);
    }
}

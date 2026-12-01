using Sufficit.Graphics.Animation;
using Sufficit.Graphics.Viewer;
using Sufficit.Graphics.WebGpu;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C28: a crowd is one instanced draw per mesh and material; each instance's object entry points at its own palette.
public class WebGpuCrowdTests(ITestOutputHelper output)
{
    private static readonly OrbitCamera Camera = new() { Target = new(0, 1, 0), Radius = 30, Beta = 1.1f, Far = 500 };
    private static readonly SceneLighting Lighting = new() { Environment = null };

    private static (Scene Scene, SkinnedCrowd Crowd) Crowd(int count)
    {
        var (_, body, walk, wave) = Mannequin.Create();
        var crowd = new SkinnedCrowd(body, count, [walk, wave]);
        for (var c = 0; c < count; c++)
        {
            crowd.Place(c, new Vector3(c % 10 * 1.5f - 7, 0, c / 10 * 1.5f - 7), Quaternion.Identity);
            crowd.Play(c, c % 2, c * .1f);
        }
        var scene = new Scene();
        scene.Add(crowd.Root);
        return (scene, crowd);
    }

    private static void Update(SkinnedCrowd crowd, float dt = .016f) =>
        crowd.Update(dt, Camera.Position, Camera.View * Camera.Projection(1.5f));

    [Fact]
    public void ACrowdIsOneDrawWithAPalettePerInstance()
    {
        var (scene, crowd) = Crowd(50);
        Update(crowd);
        var frame = new FrameBuilder(scene, new GpuResources(scene));
        var p = new PacketReader(frame.Build(Camera, 1.5f, Lighting));
        Assert.Equal(1, p.Header(1));                      // one draw for 50 characters
        Assert.Equal(50, p.Header(7));
        Assert.Equal(50 * crowd.JointCount, p.Header(3));  // every palette, in instance order
        foreach (var (slot, offset) in p.Updated)
        {
            var model = new Matrix4x4(p.Words[offset], p.Words[offset + 1], p.Words[offset + 2], p.Words[offset + 3], p.Words[offset + 4],
                p.Words[offset + 5], p.Words[offset + 6], p.Words[offset + 7], p.Words[offset + 8], p.Words[offset + 9], p.Words[offset + 10],
                p.Words[offset + 11], p.Words[offset + 12], p.Words[offset + 13], p.Words[offset + 14], p.Words[offset + 15]);
            var instance = Enumerable.Range(0, 50).Single(c => crowd.Levels[0].Node.Instances!.Translation(c) == model.Translation);
            Assert.Equal((uint)(instance * crowd.JointCount), p.U(offset + 32));   // joint offset
            Assert.Equal(1u, p.U(offset + 33));                                     // skinned
            Assert.Equal(crowd.Poses.Palette(instance)[3], p.Joint(instance * crowd.JointCount + 3));
        }
    }

    [Fact]
    public void AnimatedCharactersInPlaceResendNoObjects()
    {
        var (scene, crowd) = Crowd(30);
        Update(crowd);
        var frame = new FrameBuilder(scene, new GpuResources(scene));
        frame.Build(Camera, 1.5f, Lighting);
        Update(crowd);
        var p = new PacketReader(frame.Build(Camera, 1.5f, Lighting));
        Assert.Equal(0, p.Header(2));                      // poses changed, entries did not
        Assert.Equal(30 * crowd.JointCount, p.Header(3));
        crowd.Place(4, new Vector3(0, 0, 30), Quaternion.Identity);
        Assert.Equal(30, new PacketReader(frame.Build(Camera, 1.5f, Lighting)).Header(2) + 29);   // only the one that walked
    }

    [Fact]
    public void HiddenInstancesAndFarLevelsDrawSeparately()
    {
        var (scene, crowd) = Crowd(20);
        crowd.AddLevel(Mannequin.Mesh(false), 36);
        Update(crowd);
        var frame = new FrameBuilder(scene, new GpuResources(scene));
        var p = new PacketReader(frame.Build(Camera, 1.5f, Lighting));
        Assert.Equal(20, p.Header(7));                     // 35 to 37 m from the camera: some near, some far
        Assert.Equal(2, p.Header(1));                      // one draw per level
        Assert.Equal(20 * crowd.JointCount, p.Header(3));  // the palettes are shared by both levels
        crowd.Levels[0].Node.Instances!.SetVisible(0, false);
        crowd.Levels[1].Node.Instances!.SetVisible(0, false);
        Assert.Equal(19, new PacketReader(frame.Build(Camera, 1.5f, Lighting)).Header(7));
    }

    [Fact]
    public void SteadyCrowdFramesAllocateNothing()
    {
        var (scene, crowd) = Crowd(200);
        crowd.AddLevel(Mannequin.Mesh(false), 32);
        var builder = new FrameBuilder(scene, new GpuResources(scene));
        for (var i = 0; i < 5; i++) { Update(crowd); builder.BuildPacket(Camera, 1.5f, Lighting); }
        var least = long.MaxValue;
        for (var round = 0; round < 3; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 20; i++)
            {
                for (var c = 0; c < 200; c += 7) crowd.Place(c, new Vector3(c % 10, 0, i * .01f), Quaternion.Identity);
                Update(crowd);
                builder.BuildPacket(Camera, 1.5f, Lighting);
            }
            least = Math.Min(least, (GC.GetAllocatedBytesForCurrentThread() - before) / 20);
        }
        output.WriteLine($"200 characters: {least} bytes allocated per update and frame");
        Assert.Equal(0, least);
    }
}

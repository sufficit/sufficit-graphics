using Sufficit.Graphics.Animation;
using Sufficit.Graphics.Viewer;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C28 on the GPU: a crowd (one instanced draw, a palette per instance) renders like one node hierarchy per character.
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeCrowdTests(ITestOutputHelper output)
{
    private const int Count = 24;

    private static (Vector3 Position, Quaternion Rotation, int Clip, float Time) Character(int c) =>
        (new Vector3(c % 6 * 1.4f - 3.5f, 0, c / 6 * 1.6f - 2.4f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, c * .7f), c % 3 == 0 ? 1 : 0, c * .37f % 1);

    // A floor of our own instead of the helper ground, which is sized from the scene's bounds: a crowd's bounds enclose
    // every pose of its clips, a node hierarchy's its current joints. The floor also dominates the casters' bounds that the
    // shadow cascades are fitted to.
    private RenderedImage Render(Scene scene)
    {
        scene.Add(new Node("floor") { Translation = new(0, -.05f, 0), Mesh = Sufficit.Graphics.Geometry.MeshBuilder.ToMesh("floor",
            Sufficit.Graphics.Geometry.MeshBuilder.Box(new(40, .1f, 40), new Sufficit.Graphics.Assets.Material { Name = "floor" })) });
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, Ground = false });
        renderer.Load(scene, frameCamera: false);
        (renderer.Camera.Radius, renderer.Camera.Beta, renderer.Camera.Target) = (11, 1.15f, new(0, .9f, 0));
        var image = renderer.Render(192, 128, 0);
        Assert.Empty(renderer.Diagnostics);
        return image;
    }

    private static Scene Nodes()
    {
        var scene = new Scene();
        for (var c = 0; c < Count; c++)
        {
            var (position, rotation, clip, time) = Character(c);
            var (root, _, walk, wave) = Mannequin.Create($"character{c}");
            (clip == 0 ? walk : wave).Apply(time);
            (root.Translation, root.Rotation) = (position, rotation);
            scene.Add(root);
        }
        return scene;
    }

    private static Scene Crowd()
    {
        var (_, body, walk, wave) = Mannequin.Create("template");
        var crowd = new SkinnedCrowd(body, Count, [walk, wave]);
        for (var c = 0; c < Count; c++)
        {
            var (position, rotation, clip, time) = Character(c);
            crowd.Place(c, position, rotation);
            crowd.Play(c, clip, time);
            crowd.Evaluate(c);
        }
        var scene = new Scene();
        scene.Add(crowd.Root);
        return scene;
    }

    [SkippableFact]
    public void ACrowdRendersLikeOneNodePerCharacter()
    {
        var nodes = Render(Nodes());
        var crowd = Render(Crowd());
        if (Environment.GetEnvironmentVariable("SG_CROWD_SHOTS") is { Length: > 0 } shots) { nodes.SavePng(Path.Combine(shots, "nodes.png")); crowd.SavePng(Path.Combine(shots, "crowd.png")); }
        var comparison = nodes.Compare(crowd);
        output.WriteLine($"{comparison}");
        Assert.True(comparison.MeanDifference < .01, $"{comparison}");
        // Something was drawn: the characters cover part of the frame.
        Assert.True(crowd.Rgba.Where((_, i) => i % 4 == 0).Count(r => r > 150) > 500);
    }
}

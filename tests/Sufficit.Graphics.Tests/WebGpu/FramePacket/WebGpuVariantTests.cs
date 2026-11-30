using Sufficit.Graphics.WebGpu;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>Material variants on the GPU side: every variant is resident and switching only changes material ids.</summary>
public class WebGpuVariantTests(ITestOutputHelper output)
{
    private static readonly OrbitCamera Camera = new() { Target = Vector3.Zero, Radius = 6, Beta = 1.1f, Far = 100 };

    private static PacketReader Frame(FrameBuilder builder) => new(builder.Build(Camera, 1, new SceneLighting { Environment = null }));

    [Fact]
    public void EveryVariantMaterialIsRegisteredAtLoad()
    {
        var (scene, _, _, paints) = MaterialVariantTests.Product();
        var resources = new GpuResources(scene);
        // The default material slot plus the five paints, although only two are drawn.
        Assert.Equal(6, resources.Materials.Count);
        foreach (var paint in paints) Assert.NotEqual(resources.MaterialId(null), resources.MaterialId(paint));
    }

    [Fact]
    public void SwitchingVariantsUploadsNothingAndResendsNoObject()
    {
        var (scene, body, sole, paints) = MaterialVariantTests.Product();
        var resources = new GpuResources(scene);
        var builder = new FrameBuilder(scene, resources);
        Frame(builder);
        Frame(builder);
        var counts = (resources.Meshes.Count, resources.Materials.Count, resources.Textures.Count, resources.Pipelines.Count);
        var meshes = Frame(builder).Draws(1).Order().ToArray();

        for (var round = 0; round < 2; round++)
            for (var variant = 0; variant < scene.MaterialVariants.Count; variant++)
            {
                scene.SelectVariant(variant);
                builder.Sync();
                Assert.Equal(counts, (resources.Meshes.Count, resources.Materials.Count, resources.Textures.Count, resources.Pipelines.Count));
                Assert.Empty(resources.ChangedMaterials);
                Assert.Empty(resources.PendingMaterialReleases);
                Assert.Empty(resources.PendingMeshReleases);
                var p = Frame(builder);
                Assert.Equal(0, p.Header(2));                     // no object entry is sent again
                Assert.Equal(meshes, p.Draws(1).Order().ToArray()); // the same meshes
                var materials = p.Draws(2);
                Assert.Contains((uint)resources.MaterialId(body.Material), materials);
                Assert.Contains((uint)resources.MaterialId(sole.Material), materials);
            }
        Assert.Same(paints[2], body.Material);
        scene.ResetVariant();
        Assert.Contains((uint)resources.MaterialId(paints[0]), Frame(builder).Draws(2));
    }

    [Fact]
    public void SteadyFramesAfterASwitchAllocateNoMoreThanBefore()
    {
        var (scene, _, _, _) = MaterialVariantTests.Product();
        var builder = new FrameBuilder(scene, new GpuResources(scene));
        var lighting = new SceneLighting { Environment = null };
        var before = Steady(builder, lighting);
        scene.SelectVariant(2);
        var after = Steady(builder, lighting);
        output.WriteLine($"{before} bytes per steady frame before a switch, {after} after");
        Assert.InRange(after, 0, Math.Min(before, 4096));
    }

    // Least bytes per frame of three rounds, after a few warm-up frames (see FrameAllocationTests).
    private static long Steady(FrameBuilder builder, SceneLighting lighting)
    {
        for (var i = 0; i < 5; i++) builder.BuildPacket(Camera, 1.5f, lighting);
        var least = long.MaxValue;
        for (var round = 0; round < 3; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 20; i++) builder.BuildPacket(Camera, 1.5f, lighting);
            least = Math.Min(least, (GC.GetAllocatedBytesForCurrentThread() - before) / 20);
        }
        return least;
    }
}

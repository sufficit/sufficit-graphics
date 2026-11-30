using System.Runtime.InteropServices;
using Sufficit.Graphics.Effects;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

public class WebGpuWaterTests
{
    private static uint U(float[] w, int i) => BitConverter.SingleToUInt32Bits(w[i]);

    [Fact]
    public void WaterAddsAMirrorPassAndItsBlock()
    {
        var scene = new Scene();
        scene.Add(new Node("pillar") { Translation = new(0, 1, 0), Mesh = MeshBuilder.ToMesh("p", MeshBuilder.Box(new(1, 3, 1))) });
        scene.Add(new Node("sunk") { Translation = new(4, -3, 0), Mesh = MeshBuilder.ToMesh("s", MeshBuilder.Box(Vector3.One)) });
        var water = new WaterSurface { Center = new(0, .5f, 0), Size = new(20, 20), Resolution = 8 };
        scene.Water.Add(water);
        var resources = new GpuResources(scene, scene.Water);
        Assert.Equal(81, resources.Meshes[resources.WaterMeshes[water]].VertexCount);

        var camera = new OrbitCamera { Target = Vector3.Zero, Radius = 15, Beta = 1.1f };
        var words = MemoryMarshal.Cast<byte, float>(new FrameBuilder(scene, resources).Build(camera, 1, new SceneLighting { Shadows = false })).ToArray();
        Assert.Equal(1u, U(words, 12));                       // one water surface
        Assert.Equal((uint)WaterBlock.Words, U(words, 13));
        Assert.Equal(1u, U(words, 15));                       // mirror pass
        Assert.Equal(1u, U(words, 11));                       // only the pillar reaches above the water
        Assert.Equal(U(words, 1), U(words, 14));              // every main draw is opaque here

        var mirror = FrameBuilder.HeaderWords + FrameBuilder.GlobalWords;
        Assert.Equal(new Vector4(0, 1, 0, -.45f), new Vector4(words[mirror + 260], words[mirror + 261], words[mirror + 262], words[mirror + 263]));
        // The mirrored eye sits below the water by the same height the real eye is above it.
        var eye = camera.Position;
        Assert.Equal(1 - eye.Y, words[mirror + 17], 3);

        // The water blocks come before the (empty) light, cluster and tint sections and the pass graph, which is last.
        var block = words.Length - (int)(U(words, 39) * U(words, 40)) - WaterBlock.Words;
        Assert.Equal((uint)resources.WaterMeshes[water], U(words, block));
        Assert.Equal(3u, U(words, block + 2));                // three default waves
        Assert.Equal(1u, U(words, block + 3));                // mirror on
        Assert.Equal(.5f, words[block + 5]);                  // level
        Assert.Equal(water.Waves[0].Omega, words[block + 20], 4);
    }

    [Fact]
    public void GridHasUpNormalsAndOutwardWinding()
    {
        var grid = MeshBuilder.Grid(4, 2, 4);
        Assert.Equal(25, grid.VertexCount);
        Assert.Equal(4 * 4 * 6, grid.Indices!.Length);
        var (a, b, c) = (grid.Positions[grid.Indices[0]], grid.Positions[grid.Indices[1]], grid.Positions[grid.Indices[2]]);
        Assert.True(Vector3.Cross(b - a, c - a).Y > 0);
        Assert.Equal(new Vector3(-2, 0, -1), grid.Positions[0]);
    }
}

using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Effects;
using Xunit;

namespace Sufficit.Graphics.Tests;

public sealed class FoliageResponseTests
{
    [Fact]
    public void ShapesKeepCardHingesAndTextureSeamsTogether()
    {
        var leaf = new MeshPrimitive
        {
            Positions = [new(.5f, 1, 0), new(3, 1, 0), new(3, 1, 1), new(3, 1, 0), new(3, 1, 1), new(4, 1, .5f),
                new(-.5f, 2, 0), new(-3, 2, 0), new(-3, 2, 1), new(-4, 2, .5f)],
            Indices = [0, 1, 2, 3, 4, 5, 6, 7, 8, 7, 9, 8]
        };
        var (a, b) = FoliageResponse.BuildShapes(leaf);
        Assert.Equal(Vector3.Zero, a[0]);
        Assert.Equal(Vector3.Zero, b[6]);
        Assert.Equal(a[1], a[3]);
        Assert.Equal(b[2], b[4]);
        Assert.NotEqual(Vector3.Zero, a[5]);
        Assert.NotEqual(a[5], a[9]);
        Assert.NotEqual(Vector3.Zero, Vector3.Cross(a[5], b[5]));
    }

    [Fact]
    public void RainStopsAtTheFirstSurfaceAndRespectsShelter()
    {
        static MeshPrimitive Plane(float y) => new()
        {
            Positions = [new(0, y, 0), new(0, y, 1), new(1, y, 0), new(1, y, 1)],
            Indices = [0, 1, 2, 2, 1, 3],
            Material = new Material { DoubleSided = true }
        };
        var crown = Plane(1);
        var scene = new Scene();
        var mesh = new Mesh();
        mesh.Primitives.Add(crown);
        scene.Add(new Node { Mesh = mesh });

        var exposed = FoliageResponse.SampleRainContacts(scene, scene.ComputeBounds(), new HashSet<MeshPrimitive> { crown });
        Assert.Equal(64, exposed.Length);
        Assert.All(exposed, point => Assert.InRange(point.Y, 1, 1.001f));

        mesh.Primitives.Add(Plane(2));
        var sheltered = FoliageResponse.SampleRainContacts(scene, scene.ComputeBounds(), new HashSet<MeshPrimitive> { crown });
        Assert.Empty(sheltered);
    }

    [Fact]
    public void WetnessAccumulatesAndDriesWithinItsLimits()
    {
        Assert.Equal(.92f, FoliageResponse.AdvanceWetness(0, 1, 5, .3f, .15f, .92f));
        Assert.Equal(0, FoliageResponse.AdvanceWetness(.92f, 0, 8, .3f, .15f, .92f));
        Assert.Equal(.5f, FoliageResponse.AdvanceWetness(.5f, 1, -1, .3f, .15f));
    }
}

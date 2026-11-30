using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

public class PickingTests
{
    private static Node Sphere(Scene scene, string name, Vector3 at, float radius = 1, Material? material = null)
    {
        var node = scene.Add(new Node(name) { Translation = at });
        node.Mesh = MeshBuilder.ToMesh(name, MeshBuilder.Sphere(radius, 24, 12, material));
        return node;
    }

    [Fact]
    public void RayMeetsBoxAtItsEntryAndMissesBeside()
    {
        var box = new BoundingBox(new(-1), new(1));
        Assert.True(new Ray(new(0, 0, 5), -Vector3.UnitZ).Intersects(box, out var distance));
        Assert.Equal(4, distance, 4);
        Assert.True(new Ray(Vector3.Zero, Vector3.UnitX).Intersects(box, out distance));
        Assert.Equal(0, distance);
        Assert.False(new Ray(new(3, 0, 5), -Vector3.UnitZ).Intersects(box, out _));
        Assert.False(new Ray(new(0, 0, 5), Vector3.UnitZ).Intersects(box, out _));
        Assert.False(new Ray(Vector3.Zero, Vector3.UnitX).Intersects(BoundingBox.Empty, out _));
    }

    [Fact]
    public void RayMeetsTriangleAndReportsTheSide()
    {
        var (a, b, c) = (new Vector3(-1, -1, 0), new Vector3(1, -1, 0), new Vector3(0, 1, 0));
        Assert.True(new Ray(new(0, 0, 3), -Vector3.UnitZ).Intersects(a, b, c, out var distance, out var front));
        Assert.Equal(3, distance, 4);
        Assert.True(front);
        Assert.True(new Ray(new(0, 0, -3), Vector3.UnitZ).Intersects(a, b, c, out _, out front));
        Assert.False(front);
        Assert.False(new Ray(new(2, 0, 3), -Vector3.UnitZ).Intersects(a, b, c, out _, out _));
        Assert.False(new Ray(new(0, 0, 3), Vector3.UnitZ).Intersects(a, b, c, out _, out _));
        Assert.False(new Ray(new(0, 0, 3), Vector3.UnitX).Intersects(a, b, c, out _, out _));
    }

    [Fact]
    public void RaycastReturnsTheClosestVisibleNode()
    {
        var scene = new Scene();
        var near = Sphere(scene, "near", new(0, 0, 2));
        var far = Sphere(scene, "far", new(0, 0, -4));
        var ray = new Ray(new(0, 0, 10), new(0, 0, -5));
        var hit = scene.Raycast(ray);
        Assert.NotNull(hit);
        Assert.Same(near, hit.Node);
        Assert.Equal(7, hit.Distance, 2);
        Assert.Equal(3, hit.Point.Z, 2);
        Assert.True(hit.Normal.Z > .9f);
        Assert.Same(near.Mesh!.Primitives[0], hit.Primitive);

        near.Visible = false;
        Assert.Same(far, scene.Raycast(ray)!.Node);
        near.Visible = true;
        Assert.Same(far, scene.Raycast(ray, filter: n => n != near)!.Node);
        Assert.Null(scene.Raycast(ray, maxDistance: 5));
        Assert.Null(scene.Raycast(new Ray(new(5, 0, 10), -Vector3.UnitZ)));
        Assert.Null(scene.Raycast(new Ray(Vector3.Zero, Vector3.Zero)));
    }

    [Fact]
    public void RaycastFollowsParentTransformsAndHiddenAncestors()
    {
        var scene = new Scene();
        var parent = scene.Add(new Node("parent") { Translation = new(10, 0, 0), Scale = new(2) });
        var child = parent.AddChild(new Node("child") { Translation = new(0, 3, 0), Mesh = MeshBuilder.ToMesh("s", MeshBuilder.Sphere(1, 24, 12)) });
        // World centre (10, 6, 0), world radius 2.
        var hit = scene.Raycast(new Ray(new(10, 6, 20), -Vector3.UnitZ));
        Assert.Same(child, hit!.Node);
        Assert.Equal(18, hit.Distance, 1);
        parent.Visible = false;
        Assert.Null(scene.Raycast(new Ray(new(10, 6, 20), -Vector3.UnitZ)));
    }

    [Fact]
    public void BackFacesArePickedOnlyWhenTheMaterialIsDoubleSided()
    {
        var scene = new Scene();
        var material = new Material();
        Sphere(scene, "shell", Vector3.Zero, 2, material);
        // From the centre every triangle shows its back.
        var inside = new Ray(Vector3.Zero, Vector3.UnitX);
        Assert.Null(scene.Raycast(inside));
        material.DoubleSided = true;
        Assert.Equal(2, scene.Raycast(inside)!.Distance, 1);
        // A mirrored node still shows its front from outside.
        material.DoubleSided = false;
        scene.Nodes[0].Scale = new(-1, 1, 1);
        Assert.Equal(8, scene.Raycast(new Ray(new(10, 0, 0), -Vector3.UnitX))!.Distance, 1);
    }

    [Fact]
    public void CameraRayPassesThroughTheTargetAtTheCentreAndMatchesTheProjection()
    {
        var camera = new OrbitCamera { Target = new(1, 2, 3), Radius = 8, Alpha = .7f, Beta = 1.1f };
        var centre = camera.ScreenRay(.5f, .5f, 1.6f);
        Assert.True(Vector3.Distance(centre.At(camera.Radius), camera.Target) < 1e-4f);

        // A world point projected to the screen gives back a ray that passes through it.
        var point = new Vector3(2.5f, 1.2f, 2.1f);
        var clip = Vector4.Transform(new Vector4(point, 1), camera.View * camera.Projection(1.6f));
        var (x, y) = (clip.X / clip.W * .5f + .5f, .5f - clip.Y / clip.W * .5f);
        var ray = camera.ScreenRay(x, y, 1.6f);
        var along = Vector3.Dot(point - ray.Origin, ray.Direction);
        Assert.True(Vector3.Distance(ray.At(along), point) < 1e-3f);
    }
}

using Sufficit.Graphics.Geometry;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>Annotations (hotspots): projection to the view, the facing test and occlusion spread over frames.</summary>
public class AnnotationTests(ITestOutputHelper output)
{
    private const float Fov = .8f;
    private static readonly Matrix4x4 Projection = Matrix4x4.CreatePerspectiveFieldOfView(Fov, 1, .1f, 100);

    private static Matrix4x4 View(Vector3 eye) => Matrix4x4.CreateLookAt(eye, Vector3.Zero, Vector3.UnitY);

    private static AnnotationPlacement Place(Annotation annotation, Vector3 eye) =>
        AnnotationLayout.Place(annotation, View(eye) * Projection, eye, out _);

    // A unit cube at the origin: its faces are at ±0.5.
    private static Scene Cube(out Node node)
    {
        var scene = new Scene();
        node = scene.Add(new Node("cube") { Mesh = MeshBuilder.ToMesh("cube", MeshBuilder.Box(Vector3.One)) });
        return scene;
    }

    [Fact]
    public void AnchorsProjectToViewFractionsFromTheTopLeft()
    {
        var eye = new Vector3(0, 0, 5);
        var centre = Place(new Annotation("centre", Vector3.Zero), eye);
        Assert.Equal((.5f, .5f, AnnotationVisibility.Visible), (centre.X, centre.Y, centre.Visibility));
        Assert.Equal(5, centre.Depth, 4);

        // One metre right and up at five metres: tan(half fov) * 5 metres span half the view.
        var offset = .5f / (5 * MathF.Tan(Fov / 2));
        var corner = Place(new Annotation("corner", new Vector3(1, 1, 0)), eye);
        Assert.Equal(.5f + offset, corner.X, 4);
        Assert.Equal(.5f - offset, corner.Y, 4);
        Assert.True(corner.IsVisible);
    }

    [Fact]
    public void AnchorsBehindTheCameraOrOutsideTheViewAreOffscreen()
    {
        var eye = new Vector3(0, 0, 5);
        Assert.Equal(AnnotationVisibility.Offscreen, Place(new Annotation("behind", new Vector3(0, 0, 9)), eye).Visibility);
        Assert.Equal(AnnotationVisibility.Offscreen, Place(new Annotation("aside", new Vector3(50, 0, 0)), eye).Visibility);
        Assert.Equal(AnnotationVisibility.Offscreen, Place(new Annotation("hidden", Vector3.Zero) { Visible = false }, eye).Visibility);
    }

    [Fact]
    public void NormalsHideAnchorsThatFaceAway()
    {
        var eye = new Vector3(0, 0, 5);
        Assert.Equal(AnnotationVisibility.Visible, Place(new Annotation("front", new(0, 0, .5f), null, Vector3.UnitZ), eye).Visibility);
        Assert.Equal(AnnotationVisibility.FacingAway, Place(new Annotation("back", new(0, 0, -.5f), null, -Vector3.UnitZ), eye).Visibility);

        // The node's rotation turns the normal: a front normal on a node turned half a turn faces away.
        var turned = new Node { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI) };
        Assert.Equal(AnnotationVisibility.FacingAway, Place(new Annotation("turned", new(0, 0, .5f), turned, Vector3.UnitZ), eye).Visibility);
        // Non-uniform scale: a 45° normal on a node squashed along X leans towards Z (inverse transpose), so it still faces the camera
        // even though the plain transform would bend it away from an eye placed along the surface.
        var squashed = new Node { Scale = new(.1f, 1, 1) };
        var slanted = new Annotation("slanted", Vector3.Zero, squashed, Vector3.Normalize(new(1, 0, -1)));
        Assert.Equal(AnnotationVisibility.Visible, Place(slanted, new Vector3(5, 0, -.2f)).Visibility);
    }

    [Fact]
    public void AnchorsFollowTheirNode()
    {
        var eye = new Vector3(0, 0, 5);
        var node = new Node { Translation = new(1, 0, 0) };
        var annotation = new Annotation("follow", Vector3.Zero, node);
        var right = Place(annotation, eye).X;
        Assert.Equal(Place(new Annotation("world", new(1, 0, 0)), eye).X, right, 5);
        node.Translation = new(-1, 0, 0);
        Assert.True(Place(annotation, eye).X < .5f);
        Assert.Equal(new Vector3(-1, 0, 0), annotation.WorldPosition);
    }

    [Fact]
    public void AnchorsBehindGeometryAreOccluded()
    {
        var scene = Cube(out _);
        var front = new Annotation("front", new(0, 0, .5f));
        var back = new Annotation("back", new(0, 0, -.5f));
        scene.Annotations.AddRange([front, back]);
        var layout = new AnnotationLayout();
        var placements = layout.Update(scene, View(new(0, 0, 5)), Projection);
        // The front face carries its anchor (the margin keeps it visible); the back anchor is behind the cube.
        Assert.Equal([AnnotationVisibility.Visible, AnnotationVisibility.Occluded], placements.ToArray().Select(p => p.Visibility));
    }

    [Fact]
    public void OcclusionTestsAreSpreadOverFramesAndAStillViewRepeatsNone()
    {
        var scene = Cube(out var cube);
        for (var i = 0; i < 3; i++) scene.Annotations.Add(new Annotation($"a{i}", new(i * .2f - .2f, 0, -.5f)));
        var layout = new AnnotationLayout { OcclusionTestsPerFrame = 1 };
        var view = View(new(0, 0, 5));
        int Occluded() => layout.Update(scene, view, Projection).ToArray().Count(p => p.Visibility == AnnotationVisibility.Occluded);
        Assert.Equal([1, 2, 3], new[] { Occluded(), Occluded(), Occluded() });

        // Nothing moved: the verdicts are kept and no test runs, so hiding the cube goes unnoticed...
        cube.Visible = false;
        Assert.Equal(3, Occluded());
        // ...until the layout is invalidated, or the camera moves.
        layout.Invalidate();
        Assert.Equal([2, 1, 0], new[] { Occluded(), Occluded(), Occluded() });
        // A moved camera tests them again in turn; until its turn, each keeps its last verdict.
        cube.Visible = true;
        view = View(new(0, .01f, 5));
        Assert.Equal([1, 2, 3], new[] { Occluded(), Occluded(), Occluded() });
    }

    [Fact]
    public void OcclusionCanBeTurnedOffPerAnnotationOrForTheLayout()
    {
        var scene = Cube(out _);
        scene.Annotations.Add(new Annotation("back", new(0, 0, -.5f)) { Occlude = false });
        Assert.True(new AnnotationLayout().Update(scene, View(new(0, 0, 5)), Projection)[0].IsVisible);
        scene.Annotations[0].Occlude = true;
        Assert.True(new AnnotationLayout { OcclusionTestsPerFrame = 0 }.Update(scene, View(new(0, 0, 5)), Projection)[0].IsVisible);
        Assert.Equal(AnnotationVisibility.Occluded, new AnnotationLayout().Update(scene, View(new(0, 0, 5)), Projection)[0].Visibility);
    }

    [Fact]
    public void AScenewithoutAnnotationsCostsNothing()
    {
        var layout = new AnnotationLayout();
        Assert.True(layout.Update(Cube(out _), View(new(0, 0, 5)), Projection).IsEmpty);
        Assert.True(layout.Placements.IsEmpty);
    }

    [Fact]
    public void SteadyFramesWhileOrbitingAllocateNothing()
    {
        var scene = Cube(out _);
        for (var i = 0; i < 12; i++)
        {
            var angle = i * MathF.Tau / 12;
            var normal = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
            scene.Annotations.Add(new Annotation($"a{i}", normal * .5f, scene.Nodes[0], normal));
        }
        var layout = new AnnotationLayout();
        var frame = 0;
        void Orbit()
        {
            var angle = frame++ * .05f;
            layout.Update(scene, View(new Vector3(MathF.Cos(angle), .3f, MathF.Sin(angle)) * 5), Projection);
        }
        for (var i = 0; i < 20; i++) Orbit();
        // The least of three rounds: tiered compilation can allocate on this thread (see FrameAllocationTests).
        var bytes = long.MaxValue;
        for (var round = 0; round < 3; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 100; i++) Orbit();
            bytes = Math.Min(bytes, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        output.WriteLine($"{bytes} bytes over 100 orbiting frames with 12 annotations");
        Assert.InRange(bytes, 0, 1024);
    }

    [Fact]
    public void AnnotationsFromAHitAreAnchoredToTheNodeThatWasHit()
    {
        var scene = Cube(out var cube);
        (cube.Translation, cube.Rotation, cube.Scale) = (new(2, 0, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitY, .5f), new(1, 2, 1));
        var hit = scene.Raycast(new Ray(new(2, 0, 10), -Vector3.UnitZ))!;
        var annotation = Annotation.FromHit("hit", hit);
        Assert.Same(cube, annotation.Node);
        Assert.True(Vector3.Distance(hit.Point, annotation.WorldPosition) < 1e-4f);
        // The local normal turned back to world space is the hit normal.
        Matrix4x4.Invert(cube.WorldMatrix, out var inverse);
        var world = Vector3.Normalize(Vector3.TransformNormal(annotation.Normal!.Value, Matrix4x4.Transpose(inverse)));
        Assert.True(Vector3.Dot(world, hit.Normal) > .9999f, $"{world} vs {hit.Normal}");
        // Moving the node moves the anchor with it.
        cube.Translation += Vector3.UnitY;
        Assert.True(Vector3.Distance(hit.Point + Vector3.UnitY, annotation.WorldPosition) < 1e-4f);
    }
}

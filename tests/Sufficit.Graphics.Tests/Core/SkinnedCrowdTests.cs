using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.Animation;
using Sufficit.Graphics.Viewer;

namespace Sufficit.Graphics.Tests;

// C28: a crowd evaluates each character's pose in C# into its own palette, with a level of detail by distance and view.
public class SkinnedCrowdTests
{
    private static readonly Matrix4x4 Everywhere = Matrix4x4.CreateOrthographic(1000, 1000, -1000, 1000);

    private static void Near(Matrix4x4 expected, Matrix4x4 actual, float tolerance = 1e-5f)
    {
        for (var r = 0; r < 4; r++)
            for (var c = 0; c < 4; c++)
                Assert.True(MathF.Abs(expected[r, c] - actual[r, c]) <= tolerance, $"[{r},{c}] {expected[r, c]} != {actual[r, c]}");
    }

    [Theory]
    [InlineData(0, 0f)]
    [InlineData(0, .37f)]
    [InlineData(1, 1.6f)]
    public void PalettesEqualTheJointMatricesOfAPosedHierarchy(int clip, float time)
    {
        var (_, body, walk, wave) = Mannequin.Create();
        var crowd = new SkinnedCrowd(body, 3, [walk, wave]);
        crowd.Play(1, clip, time);
        crowd.Evaluate(1);
        // The same character as joint nodes, posed by the clip itself.
        var (root, single, ownWalk, ownWave) = Mannequin.Create();
        (clip == 0 ? ownWalk : ownWave).Apply(time);
        root.Translation = new Vector3(5, 0, -2);          // the character's own placement does not enter its palette
        var expected = new Matrix4x4[crowd.JointCount];
        single.Skin!.ComputeJointMatrices(single, expected);
        var palette = crowd.Poses.Palette(1);
        for (var j = 0; j < expected.Length; j++) Near(expected[j], palette[j]);
        // Palettes are packed character after character.
        Assert.Equal(3 * crowd.JointCount, crowd.Poses.Matrices.Length);
        Assert.Equal(palette[4], crowd.Poses.Matrices[crowd.JointCount + 4]);
    }

    [Fact]
    public void IntervalsDoubleWithDistanceAndOutOfView()
    {
        var lod = new CrowdLod { Distances = [10, 20], OutOfViewInterval = 6 };
        Assert.Equal(1, lod.Interval(0, true));
        Assert.Equal(1, lod.Interval(9.9f, true));
        Assert.Equal(2, lod.Interval(10, true));
        Assert.Equal(4, lod.Interval(500, true));
        Assert.Equal(6, lod.Interval(1, false));
        // Staggered: one in four characters per frame at an interval of 4, each one every fourth frame.
        Assert.Equal(25, Enumerable.Range(0, 100).Count(c => CrowdLod.IsDue(c, 7, 4)));
        Assert.Equal(1, Enumerable.Range(0, 8).Count(f => CrowdLod.IsDue(3, f, 8)));
        Assert.True(CrowdLod.IsDue(3, 5, 1));
    }

    [Fact]
    public void FarAndHiddenCharactersAreEvaluatedLessOften()
    {
        var (_, body, walk, wave) = Mannequin.Create();
        var crowd = new SkinnedCrowd(body, 40, [walk, wave]) { Lod = new CrowdLod { Distances = [10], OutOfViewInterval = 8 } };
        // Twenty characters 5 m from the viewer, twenty 50 m away.
        for (var c = 0; c < 40; c++) crowd.Place(c, new Vector3(c < 20 ? 4 : 50, 0, c < 20 ? c * .2f : c), Quaternion.Identity);
        crowd.Update(.016f, Vector3.Zero, Everywhere);
        Assert.Equal(20 + 10, crowd.Evaluated);
        crowd.Update(.016f, Vector3.Zero, Everywhere);
        Assert.Equal(20 + 10, crowd.Evaluated);            // near every frame, far every second frame
        Assert.Equal(40, crowd.InView);
        // A view that sees nothing: every character is out of view (one in eight per frame).
        var away = Matrix4x4.CreateLookAt(Vector3.Zero, new Vector3(-1, 0, 0), Vector3.UnitY) * Matrix4x4.CreatePerspectiveFieldOfView(.3f, 1, .1f, 100);
        crowd.Update(.016f, Vector3.Zero, away);
        Assert.Equal(0, crowd.InView);
        Assert.Equal(5, crowd.Evaluated);
        // Play makes the pose due at once.
        crowd.Play(39, 1, .5f);
        crowd.Update(.016f, Vector3.Zero, away);
        Assert.Contains(39, Enumerable.Range(0, 40).Where(c => crowd.TimeOf(c) > .5f));
    }

    [Fact]
    public void MeshLevelsFollowTheDistance()
    {
        var (_, body, walk, _) = Mannequin.Create();
        var crowd = new SkinnedCrowd(body, 3, [walk]);
        var low = crowd.AddLevel(Mannequin.Mesh(false), 20);
        Assert.Throws<ArgumentException>(() => crowd.AddLevel(Mannequin.Mesh(false), 10));
        crowd.Place(0, new Vector3(0, 0, 5), Quaternion.Identity);
        crowd.Place(1, new Vector3(0, 0, 25), Quaternion.Identity);
        crowd.Place(2, new Vector3(0, 0, 60), Quaternion.Identity);
        crowd.Update(0, Vector3.Zero, Everywhere);
        var (near, far) = (crowd.Levels[0].Node.Instances!, low.Node.Instances!);
        Assert.Equal([true, false, false], Enumerable.Range(0, 3).Select(near.IsVisible));
        Assert.Equal([false, true, true], Enumerable.Range(0, 3).Select(far.IsVisible));
        // Both levels share the transforms and the palettes.
        Assert.Same(near.Poses, far.Poses);
        Assert.Equal(near.Translation(2), far.Translation(2));
        Assert.Same(crowd.Root, low.Node.Parent);
    }

    [Fact]
    public void BoundsEncloseEveryPoseAndTimesLoop()
    {
        var (_, body, walk, wave) = Mannequin.Create();
        var crowd = new SkinnedCrowd(body, 1, [walk, wave]);
        var bounds = crowd.Poses.Bounds;
        Assert.InRange(bounds.Max.Y, 1.6f, 2.6f);         // the waving hand goes above the head
        Assert.InRange(bounds.Min.Y, -.6f, .3f);
        crowd.Play(0, 0, 2.25f);                           // the walk lasts one second
        Assert.Equal(.25f, crowd.TimeOf(0), 4);
        crowd.Update(.5f, Vector3.Zero, Everywhere);
        Assert.Equal(.75f, crowd.TimeOf(0), 4);
        Assert.Throws<ArgumentException>(() => new SkinnedCrowd(new Node("no skin"), 1, [walk]));
        Assert.Throws<ArgumentException>(() => new NodeInstances(2) { Poses = new InstancePoses(3, 12) });
    }

    [Fact]
    public void PickingTestsEachCharacterInItsOwnPose()
    {
        var (_, body, walk, wave) = Mannequin.Create();
        var crowd = new SkinnedCrowd(body, 2, [walk, wave]);
        crowd.Place(0, new Vector3(-2, 0, 0), Quaternion.Identity);
        crowd.Place(1, new Vector3(2, 0, 0), Quaternion.Identity);
        crowd.Play(1, 1, .5f);                             // the second one waves: its right hand goes above its head
        crowd.Evaluate(1);
        var scene = new Scene();
        scene.Add(crowd.Root);
        var head = scene.Raycast(new Ray(new Vector3(-2, 1.68f, 10), -Vector3.UnitZ));
        Assert.Equal(0, head?.Instance);
        // Above the heads (1.8 m) only the raised arm is hit, in its pose, not in the bind pose of the skin.
        RayHit? Above(float x0) => Enumerable.Range(0, 41).Select(i => scene.Raycast(new Ray(new Vector3(x0 + i * .05f, 1.9f, 10), -Vector3.UnitZ)))
            .FirstOrDefault(h => h is not null);
        Assert.Equal(1, Above(1)?.Instance);
        Assert.Null(Above(-3));
        // A hidden character is not picked.
        crowd.Levels[0].Node.Instances!.SetVisible(0, false);
        Assert.Null(scene.Raycast(new Ray(new Vector3(-2, 1.68f, 10), -Vector3.UnitZ)));
    }
}

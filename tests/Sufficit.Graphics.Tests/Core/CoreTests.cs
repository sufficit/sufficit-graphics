using Sufficit.Graphics.Animation;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.Tests;

public class CoreTests
{
    private static void Near(Vector3 expected, Vector3 actual, float tolerance = 1e-4f) =>
        Assert.True(Vector3.Distance(expected, actual) <= tolerance, $"Expected {expected}, got {actual}");

    [Fact]
    public void WorldMatrixComposesScaleRotationTranslationThroughParents()
    {
        var parent = new Node("parent") { Translation = new(1, 0, 0), Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2) };
        var child = parent.AddChild(new Node("child") { Translation = new(0, 0, 2), Scale = new(2, 2, 2) });
        Near(new Vector3(3, 0, 0), child.WorldPosition);
        Assert.Same(parent, child.Parent);
        Assert.Equal(["parent", "child"], parent.Traverse().Select(n => n.Name));
        Assert.Throws<InvalidOperationException>(() => child.AddChild(parent));
    }

    [Fact]
    public void LocalMatrixRoundTripsThroughDecomposition()
    {
        var node = new Node { Translation = new(1, 2, 3), Rotation = Quaternion.Normalize(new(.1f, .2f, .3f, .9f)), Scale = new(1, 2, 3) };
        var copy = new Node { LocalMatrix = node.LocalMatrix };
        Near(node.Translation, copy.Translation);
        Near(node.Scale, copy.Scale);
        Assert.True(MathF.Abs(Quaternion.Dot(node.Rotation, copy.Rotation)) > .9999f);
    }

    [Fact]
    public void LookAtPointsNegativeZAtTarget()
    {
        var node = new Node { Translation = new(0, 0, 5) };
        node.LookAt(Vector3.Zero);
        Near(-Vector3.UnitZ, Vector3.Transform(-Vector3.UnitZ, node.Rotation));
        node.Translation = new(5, 0, 0);
        node.LookAt(Vector3.Zero);
        Near(-Vector3.UnitX, Vector3.Transform(-Vector3.UnitZ, node.Rotation));
    }

    [Fact]
    public void SamplerInterpolatesLinearStepAndCubicSpline()
    {
        var linear = new AnimationSampler { Times = [0, 1, 2], Values = [0, 0, 0, 10, 0, 0, 10, 20, 0], Components = 3 };
        Span<float> r = stackalloc float[3];
        linear.Evaluate(.5f, r); Assert.Equal(5, r[0], 4);
        linear.Evaluate(1.5f, r); Assert.Equal(10, r[1], 4);
        linear.Evaluate(-1, r); Assert.Equal(0, r[0]);
        linear.Evaluate(9, r); Assert.Equal(20, r[1]);

        var step = new AnimationSampler { Times = [0, 1], Values = [0, 0, 0, 1, 1, 1], Components = 3, Interpolation = Interpolation.Step };
        step.Evaluate(.99f, r); Assert.Equal(0, r[0]);
        step.Evaluate(1, r); Assert.Equal(1, r[0]);

        // Cubic spline with zero tangents eases in/out: halfway equals the midpoint, quarter is below linear.
        var cubic = new AnimationSampler { Times = [0, 1], Components = 1, Interpolation = Interpolation.CubicSpline, Values = [0, 0, 0, 0, 1, 0] };
        Span<float> one = stackalloc float[1];
        cubic.Evaluate(.5f, one); Assert.Equal(.5f, one[0], 4);
        cubic.Evaluate(.25f, one); Assert.True(one[0] < .25f);
        cubic.Evaluate(1, one); Assert.Equal(1, one[0], 4);
    }

    [Fact]
    public void RotationChannelSlerpsAndNormalises()
    {
        var q0 = Quaternion.Identity;
        var q1 = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2);
        var node = new Node();
        var clip = new AnimationClip { Name = "turn" };
        clip.Channels.Add(new AnimationChannel
        {
            Target = node, Path = AnimationPath.Rotation,
            Sampler = new AnimationSampler { Times = [0, 1], Components = 4, Values = [q0.X, q0.Y, q0.Z, q0.W, q1.X, q1.Y, q1.Z, q1.W] }
        });
        clip.Apply(.5f);
        var expected = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 4);
        Assert.True(Quaternion.Dot(expected, node.Rotation) > .9999f);
        Assert.Equal(1, clip.Duration);
    }

    [Fact]
    public void PlayerLoopsAndCrossFades()
    {
        var node = new Node();
        AnimationClip Clip(float x) => new()
        {
            Channels = { new AnimationChannel { Target = node, Path = AnimationPath.Translation, Sampler = new AnimationSampler { Times = [0, 1], Values = [x, 0, 0, x, 0, 0] } } }
        };
        var a = Clip(0);
        var b = Clip(10);
        var player = new AnimationPlayer();
        player.Play(a);
        player.Update(2.5f);
        Assert.Equal(.5f, player.Time, 4);
        player.Play(b, fadeSeconds: 1);
        player.Update(.5f);
        Assert.InRange(node.Translation.X, 4, 6);
        player.Update(1);
        Assert.Equal(10, node.Translation.X, 4);
    }

    [Fact]
    public void SkinJointMatricesAreIdentityInBindPose()
    {
        var root = new Node("root");
        var joint = root.AddChild(new Node("joint") { Translation = new(0, 1, 0) });
        var skin = new Skin();
        skin.Joints.Add(joint);
        Matrix4x4.Invert(joint.WorldMatrix, out var inverse);
        skin.InverseBindMatrices = [inverse];
        Span<Matrix4x4> matrices = stackalloc Matrix4x4[1];
        skin.ComputeJointMatrices(null, matrices);
        Assert.True(matrices[0].IsIdentity);

        joint.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2);
        skin.ComputeJointMatrices(null, matrices);
        var primitive = new MeshPrimitive { Positions = [new(1, 1, 0)], Joints = [new JointIndices(0, 0, 0, 0)], Weights = [new(1, 0, 0, 0)] };
        var output = new Vector3[1];
        Skin.Deform(primitive, matrices, output);
        Near(new Vector3(0, 2, 0), output[0]);
    }

    [Fact]
    public void PrimitiveExpandsStripsAndComputesNormals()
    {
        var strip = new MeshPrimitive
        {
            Topology = PrimitiveTopology.TriangleStrip,
            Positions = [new(0, 0, 0), new(1, 0, 0), new(0, 1, 0), new(1, 1, 0)]
        };
        Assert.Equal([0u, 1, 2, 2, 1, 3], strip.GetTriangleIndices());
        strip.ComputeNormals();
        Assert.All(strip.Normals!, n => Near(Vector3.UnitZ, n));
        strip.ConvertToTriangleList();
        Assert.Equal(PrimitiveTopology.Triangles, strip.Topology);
    }

    [Fact]
    public void BoundingBoxIncludesAndTransforms()
    {
        var box = BoundingBox.FromPoints([new(-1, 0, 0), new(1, 2, 0)]);
        Assert.Equal(new Vector3(0, 1, 0), box.Center);
        var moved = box.Transform(Matrix4x4.CreateTranslation(0, 10, 0));
        Assert.Equal(10, moved.Min.Y);
        Assert.True(BoundingBox.Empty.IsEmpty);
        // Rotated and scaled: the result equals the box of the eight transformed corners.
        var m = Matrix4x4.CreateScale(1, 2, 3) * Matrix4x4.CreateFromYawPitchRoll(.4f, .7f, -.2f) * Matrix4x4.CreateTranslation(5, -1, 2);
        var corners = BoundingBox.Empty;
        for (var i = 0; i < 8; i++)
            corners = corners.Include(Vector3.Transform(new Vector3((i & 1) == 0 ? box.Min.X : box.Max.X, (i & 2) == 0 ? box.Min.Y : box.Max.Y, (i & 4) == 0 ? box.Min.Z : box.Max.Z), m));
        var fast = box.Transform(m);
        Assert.True(Vector3.Distance(corners.Min, fast.Min) < 1e-4f && Vector3.Distance(corners.Max, fast.Max) < 1e-4f);
        Assert.Equal(box, BoundingBox.Empty.Include(box));
    }

    [Fact]
    public void BoundsFollowTheSkinnedPose()
    {
        var scene = new Scene();
        var root = scene.Add(new Node("root"));
        var joint = root.AddChild(new Node("joint"));
        var skin = new Skin();
        skin.Joints.Add(joint);
        skin.InverseBindMatrices = [Matrix4x4.Identity];
        var primitive = new MeshPrimitive { Positions = [new(0, 0, 0), new(0, 0, 2)], Joints = [default, default], Weights = [new(1, 0, 0, 0), new(1, 0, 0, 0)] };
        root.AddChild(new Node("body") { Mesh = MeshBuilder.ToMesh("body", primitive), Skin = skin, Translation = new(50, 0, 0) });
        // Z-up content turned Y-up by the joint, as in CesiumMan; the skinned mesh node transform is ignored.
        joint.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2);
        var bounds = scene.ComputeBounds();
        Assert.Equal(2, bounds.Size.Y, 3);
        Assert.Equal(0, bounds.Size.Z, 3);
    }
}


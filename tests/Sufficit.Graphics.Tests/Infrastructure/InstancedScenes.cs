using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.Tests;

/// <summary>The same grove as nodes or as instances of one node (EXT_mesh_gpu_instancing), for comparisons.</summary>
internal static class InstancedScenes
{
    /// <summary>A tree mesh with two primitives (trunk and crown), shared by every copy.</summary>
    internal static Mesh Tree()
    {
        var bark = new Material { Name = "bark" };
        var leaves = new Material { Name = "leaves", BaseColorFactor = new(.2f, .6f, .2f, 1) };
        var mesh = MeshBuilder.ToMesh("tree", MeshBuilder.Capsule(.2f, 2, material: bark));
        var crown = MeshBuilder.Sphere(1, 16, 8, leaves);
        for (var i = 0; i < crown.Positions.Length; i++) crown.Positions[i] += new Vector3(0, 2.5f, 0);
        mesh.Primitives.Add(crown);
        return mesh;
    }

    /// <summary>Transform of copy <paramref name="i"/> of <paramref name="count"/>: a grid 4 m apart, turned and scaled a little.</summary>
    internal static (Vector3 Translation, Quaternion Rotation, Vector3 Scale) Placement(int i, int count)
    {
        var side = (int)Math.Ceiling(Math.Sqrt(count));
        return (new((i % side - side / 2) * 4, 0, (i / side - side / 2) * 4), Quaternion.CreateFromAxisAngle(Vector3.UnitY, i * .37f),
            new Vector3(.8f + i % 5 * .1f));
    }

    /// <summary>One node per tree.</summary>
    internal static Scene Nodes(int count)
    {
        var (scene, mesh) = (new Scene(), Tree());
        for (var i = 0; i < count; i++)
        {
            var (t, r, s) = Placement(i, count);
            scene.Add(new Node($"tree{i}") { Translation = t, Rotation = r, Scale = s, Mesh = mesh });
        }
        return scene;
    }

    /// <summary>One node whose instances are the trees.</summary>
    internal static Scene Instances(int count)
    {
        var (t, r, s) = (new Vector3[count], new Quaternion[count], new Vector3[count]);
        for (var i = 0; i < count; i++) (t[i], r[i], s[i]) = Placement(i, count);
        var scene = new Scene();
        scene.Add(new Node("grove") { Mesh = Tree(), Instances = new NodeInstances(t, r, s) });
        return scene;
    }
}

using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.Viewer;

/// <summary>
/// A meadow (`demo=meadow&amp;count=`): grass clumps as instances of one node, culled on the GPU from 4,096 instances on
/// (C29) with a draw distance and a fade, swaying in the wind, and a few trees (one per 800 clumps) as another instanced
/// node. <c>culling=cpu</c> keeps both on the CPU path for comparison.
/// </summary>
public static class MeadowDemo
{
    /// <summary>Metres between neighbouring clumps.</summary>
    public const float Spacing = .35f;

    /// <summary>Grass draw distance and fade width in metres.</summary>
    public const float GrassDistance = 60, GrassFade = 15;

    public static Scene Create(int count, InstanceCulling culling = InstanceCulling.Automatic, int seed = 7)
    {
        var scene = new Scene { Name = $"meadow-{count}" };
        var random = new Random(seed);
        var side = (int)Math.Ceiling(Math.Sqrt(count));
        var (t, r, s) = (new Vector3[count], new Quaternion[count], new Vector3[count]);
        for (var i = 0; i < count; i++)
        {
            t[i] = new Vector3((i % side - side / 2f + random.NextSingle() * .8f) * Spacing, 0, (i / side - side / 2f + random.NextSingle() * .8f) * Spacing);
            r[i] = Quaternion.CreateFromAxisAngle(Vector3.UnitY, random.NextSingle() * MathF.Tau);
            s[i] = new Vector3(.7f + random.NextSingle() * .6f);
        }
        scene.Add(new Node("grass")
        {
            Mesh = Clump(),
            Instances = new NodeInstances(t, r, s) { Culling = culling, DrawDistance = GrassDistance, FadeDistance = GrassFade },
        });
        var trees = Math.Max(1, count / 800);
        var (tt, tr, ts) = (new Vector3[trees], new Quaternion[trees], new Vector3[trees]);
        var extent = side * Spacing;
        for (var i = 0; i < trees; i++)
        {
            tt[i] = new Vector3((random.NextSingle() - .5f) * extent, 0, (random.NextSingle() - .5f) * extent);
            tr[i] = Quaternion.CreateFromAxisAngle(Vector3.UnitY, random.NextSingle() * MathF.Tau);
            ts[i] = new Vector3(.8f + random.NextSingle() * .6f);
        }
        scene.Add(new Node("trees") { Mesh = Tree(), Instances = new NodeInstances(tt, tr, ts) { Culling = culling } });
        return scene;
    }

    /// <summary>Three crossed blades, each a tapered strip of three segments (18 triangles), double sided.</summary>
    public static Mesh Clump()
    {
        var grass = new Material
        {
            Name = "grass", BaseColorFactor = new(.24f, .5f, .14f, 1), MetallicFactor = 0, RoughnessFactor = .85f, DoubleSided = true, WindResponse = 1,
        };
        var (positions, normals, indices) = (new List<Vector3>(), new List<Vector3>(), new List<uint>());
        for (var blade = 0; blade < 3; blade++)
        {
            var angle = blade * MathF.PI / 3;
            var (across, facing) = (new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle)), new Vector3(-MathF.Sin(angle), 0, MathF.Cos(angle)));
            var lean = facing * (.08f * (blade - 1));
            var start = (uint)positions.Count;
            for (var row = 0; row <= 3; row++)
            {
                var h = row / 3f;
                var width = .05f * (1 - h * .85f);
                var center = new Vector3(0, h * .55f, 0) + lean * h * h;
                positions.Add(center - across * width);
                positions.Add(center + across * width);
                normals.Add(Vector3.Normalize(facing + Vector3.UnitY * .3f));
                normals.Add(Vector3.Normalize(facing + Vector3.UnitY * .3f));
            }
            for (var row = 0u; row < 3; row++)
            {
                var a = start + row * 2;
                indices.AddRange([a, a + 1, a + 3, a, a + 3, a + 2]);
            }
        }
        return MeshBuilder.ToMesh("grass", new MeshPrimitive { Positions = [.. positions], Normals = [.. normals], Indices = [.. indices], Material = grass });
    }

    /// <summary>A trunk and a crown, as the forest demo's trees, in one mesh with two primitives.</summary>
    public static Mesh Tree()
    {
        var bark = new Material { Name = "bark", BaseColorFactor = new(.36f, .25f, .16f, 1), MetallicFactor = 0, RoughnessFactor = .9f, WindResponse = .2f };
        var leaves = new Material { Name = "leaves", BaseColorFactor = new(.18f, .45f, .16f, 1), MetallicFactor = 0, RoughnessFactor = .8f, WindResponse = 1 };
        var mesh = MeshBuilder.ToMesh("tree", MeshBuilder.Capsule(.25f, 3, material: bark));
        var crown = MeshBuilder.Sphere(1.4f, 16, 8, leaves);
        for (var i = 0; i < crown.Positions.Length; i++) crown.Positions[i] += new Vector3(0, 3.4f, 0);
        mesh.Primitives.Add(crown);
        return mesh;
    }
}

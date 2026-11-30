using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.Viewer;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// Deterministic frame sequences that exercise every section of the frame packet: the viewer's demos (forest, night, lake,
/// glass, many lights, live edits), the shared test scenes, material variants, instancing, skinning and morphing, lighting
/// variations, and full packets after delta ones. <see cref="PacketGoldenTests"/> pins the bytes of every frame, so a
/// refactor of the frame builder must reproduce them exactly.
/// </summary>
internal static partial class PacketScenarios
{
    /// <summary>Builds every frame of a scenario and returns the packets in order.</summary>
    internal static List<byte[]> Run(Scenario scenario)
    {
        var (builder, camera, lighting, steps) = scenario.Create();
        var packets = new List<byte[]>();
        foreach (var step in steps)
        {
            step.Change?.Invoke();
            packets.Add(builder.BuildPacket(camera, 1.5f, lighting, step.Full).ToArray());
        }
        return packets;
    }

    // The renderer's path: the drawn scene (source roots and the helper ground), resources with the water surfaces.
    private static FrameBuilder Builder(Scene scene, bool ground = true, bool timing = false)
    {
        var drawn = WebGpuRenderer.DrawnScene(scene, ground, out _);
        return new FrameBuilder(drawn, new GpuResources(drawn, scene.Water), scene) { GpuTiming = timing };
    }

    private static Step[] Frames(int count, Action? change = null, bool fullLast = true) =>
        [.. Enumerable.Range(0, count).Select(i => new Step(i == 0 ? null : change, fullLast && i == count - 1))];

    private static SceneLighting Plain() => new() { Environment = null };

    /// <summary>Every scenario, in the order of the golden file.</summary>
    internal static IReadOnlyList<Scenario> All { get; } =
    [
        new("forest", () =>
        {
            var scene = ForestDemo.Create(400);
            var camera = new OrbitCamera { Target = new(0, 1, 0), Radius = 30, Beta = 1.1f, Far = 500 };
            return (Builder(scene), camera, Plain(), Frames(5, () => { scene.Weather.Advance(1 / 30.0); camera.Alpha += .05f; }));
        }),
        new("night", () =>
        {
            var scene = NightDemo.Create();
            var camera = new OrbitCamera { Target = new(0, 1.5f, 0), Radius = 16, Beta = 1.2f, Far = 300 };
            var lighting = new SceneLighting { Environment = null, EnvironmentIntensity = .03f };
            return (Builder(scene), camera, lighting, Frames(4, () => { scene.Weather.Advance(1 / 30.0); camera.Alpha -= .03f; }));
        }),
        new("lake", () =>
        {
            var scene = LakeDemo.Create(false);
            var camera = new OrbitCamera { Target = new(0, 1, 0), Radius = 20, Beta = 1.25f, Far = 400 };
            return (Builder(scene), camera, Plain(), Frames(4, () => { scene.Weather.Advance(1 / 30.0); camera.Alpha += .02f; }));
        }),
        new("lake-calm", () =>
        {
            var scene = LakeDemo.Create(true);
            var camera = new OrbitCamera { Target = new(0, 1, 0), Radius = 20, Beta = 1.3f, Far = 400 };
            return (Builder(scene), camera, Plain(), Frames(3, () => scene.Weather.Advance(1 / 30.0)));
        }),
        new("glass", () =>
        {
            var scene = GlassDemo.Create();
            var camera = new OrbitCamera { Target = new(0, .8f, 0), Radius = 6, Beta = 1.1f, Far = 100 };
            return (Builder(scene), camera, new SceneLighting { Environment = null, TransmissiveShadowMapSize = 300 },
                Frames(3, () => camera.Alpha += .1f));
        }),
        new("glass-no-tint", () =>
        {
            var scene = GlassDemo.Create();
            var camera = new OrbitCamera { Target = new(0, .8f, 0), Radius = 6, Beta = 1.1f, Far = 100 };
            return (Builder(scene), camera, new SceneLighting { Environment = null, TransmissiveShadows = false }, Frames(2));
        }),
        new("lights", () =>
        {
            var demo = new LightsDemo(80);
            var camera = new OrbitCamera { Target = Vector3.Zero, Radius = 24, Beta = .9f, Near = .1f, Far = 400 };
            var lighting = new SceneLighting { Environment = null, PointShadows = 4, SpotShadows = 8 };
            return (Builder(demo.Scene), camera, lighting, Frames(5, () => demo.Update(.1)));
        }),
        new("live", () =>
        {
            var demo = new LiveDemo();
            var camera = new OrbitCamera { Target = Vector3.Zero, Radius = 12, Beta = 1, Far = 200 };
            var frame = 0;
            return (Builder(demo.Scene), camera, new SceneLighting(), Frames(10, () =>
            {
                demo.Update(.3);
                if (++frame == 4) LiveDemo.Highlight(demo.Scene.Nodes[^1]);
                if (frame == 6) demo.Scene.Nodes[1].Visible = false;
                if (frame == 8) demo.Scene.Nodes[1].Visible = true;
            }));
        }),
        new("everything", () =>
        {
            var scene = TestScenes.Everything();
            var camera = new OrbitCamera { Target = Vector3.Zero, Radius = 9, Beta = 1.05f, Far = 200 };
            return (Builder(scene), camera, new SceneLighting { Environment = null, ShadowCascades = 4, PointShadows = 4 },
                Frames(4, () => { scene.Weather.Advance(.05); camera.Beta += .05f; }));
        }),
        new("everything-no-shadows", () =>
        {
            var scene = TestScenes.Everything();
            var camera = new OrbitCamera { Target = Vector3.Zero, Radius = 9, Beta = 1.05f, Far = 200 };
            return (Builder(scene), camera, new SceneLighting { Environment = null, Shadows = false, Bloom = 0 }, Frames(2));
        }),
        new("everything-toggles", () =>
        {
            // Shadow arrays allocated, released and resized as the lighting changes between frames (shadow residency).
            var scene = TestScenes.Everything();
            var camera = new OrbitCamera { Target = Vector3.Zero, Radius = 9, Beta = 1.05f, Far = 200 };
            var lighting = new SceneLighting { Environment = null };
            var frame = 0;
            return (Builder(scene), camera, lighting, Frames(7, () =>
            {
                frame++;
                if (frame == 1) lighting.TransmissiveShadows = false;
                if (frame == 2) (lighting.TransmissiveShadows, lighting.TransmissiveShadowMapSize) = (true, 700);
                if (frame == 3) (lighting.PointShadows, lighting.SpotShadowMapSize) = (0, 512);
                if (frame == 4) lighting.Shadows = false;
                if (frame == 5) (lighting.Shadows, lighting.PointShadows, lighting.Bloom) = (true, 1, 0);
            }));
        }),
        new("box-fidelity", () =>
        {
            var scene = TestScenes.Box();
            var lighting = new SceneLighting { Environment = null };
            lighting.UseFidelityPreset();
            lighting.EnvironmentSH = [.. Enumerable.Range(0, 9).Select(k => new Vector3(.5f / (k + 1), .4f / (k + 1), .3f / (k + 1)))];
            lighting.EnvironmentMipLevels = 6;
            lighting.DebugView = DebugView.Roughness;
            var camera = new OrbitCamera { Target = Vector3.Zero, Radius = 3, Beta = 1.2f, FieldOfView = MathF.PI / 4, Far = 50 };
            return (Builder(scene, ground: false, timing: true), camera, lighting, Frames(2));
        }),
        new("variants", () =>
        {
            var (scene, _, _, _) = MaterialVariantTests.Product();
            var camera = new OrbitCamera { Target = Vector3.Zero, Radius = 6, Beta = 1.1f, Far = 100 };
            var variant = 0;
            return (Builder(scene), camera, Plain(), Frames(6, () =>
            {
                if (++variant % 3 == 0) scene.ResetVariant();
                else scene.SelectVariant(variant % scene.MaterialVariants.Count);
            }));
        }),
        new("instances", () =>
        {
            var scene = InstancedScenes.Instances(300);
            var grove = scene.Nodes[0];
            var camera = new OrbitCamera { Radius = 60, Beta = 1.1f, Far = 1000 };
            var frame = 0;
            return (Builder(scene), camera, Plain(), Frames(5, () =>
            {
                frame++;
                if (frame == 1) grove.Instances!.Set(7, new(1, 2, 3), Quaternion.Identity, Vector3.One);
                if (frame == 2) camera.Alpha += .2f;
                if (frame == 3) grove.Instances = new NodeInstances([new Vector3(0, 0, 0), new(5, 0, 0)], [Quaternion.Identity, Quaternion.Identity], [Vector3.One, Vector3.One]);
            }));
        }),
        new("nodes", () =>
        {
            var scene = InstancedScenes.Nodes(300);
            var camera = new OrbitCamera { Radius = 60, Beta = 1.1f, Far = 1000 };
            return (Builder(scene), camera, Plain(), Frames(3, () => scene.Nodes[3].Translation += new Vector3(0, 1, 0)));
        }),
        new("skin-morph", () =>
        {
            var (scene, joint, morphed) = Animated();
            var camera = new OrbitCamera { Target = new(0, 1, 0), Radius = 6, Beta = 1.2f, Far = 100 };
            var t = 0f;
            return (Builder(scene), camera, new SceneLighting(), Frames(4, () =>
            {
                t += .3f;
                joint.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, t);
                morphed.MorphWeights = [MathF.Sin(t) * .5f + .5f];
            }));
        }),
    ];

    // A skinned bar bent by one joint, and a box with one morph target.
    private static (Scene Scene, Node Joint, Node Morphed) Animated()
    {
        var scene = new Scene();
        var root = scene.Add(new Node("rig"));
        var joint = root.AddChild(new Node("joint") { Translation = new(0, 1, 0) });
        var skin = new Skin();
        skin.Joints.Add(root);
        skin.Joints.Add(joint);
        Matrix4x4.Invert(Matrix4x4.CreateTranslation(0, 1, 0), out var inverse);
        skin.InverseBindMatrices = [Matrix4x4.Identity, inverse];
        var bar = MeshBuilder.Box(new(.3f, 2, .3f));
        for (var i = 0; i < bar.Positions.Length; i++) bar.Positions[i] += new Vector3(0, 1, 0);
        bar.Joints = [.. bar.Positions.Select(_ => new JointIndices(0, 1, 0, 0))];
        bar.Weights = [.. bar.Positions.Select(p => new Vector4(1 - Math.Clamp(p.Y / 2, 0, 1), Math.Clamp(p.Y / 2, 0, 1), 0, 0))];
        root.AddChild(new Node("bar") { Mesh = MeshBuilder.ToMesh("bar", bar), Skin = skin });
        var box = MeshBuilder.Box(Vector3.One);
        box.Targets.Add(new MorphTarget { Positions = [.. box.Positions.Select(p => p * .3f)] });
        var morphed = scene.Add(new Node("morphed") { Translation = new(2, .5f, 0), Mesh = MeshBuilder.ToMesh("morphed", box) });
        return (scene, joint, morphed);
    }
}

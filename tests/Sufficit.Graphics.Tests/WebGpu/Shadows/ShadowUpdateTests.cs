using System.Numerics;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.Viewer;
using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// C32: shadow cost while casters animate. Far cascades are redrawn every few frames, on different frames, and keep the
/// projection they were drawn with meanwhile; the first cascade is always current; the cascades follow the light in steps.
/// </summary>
public class ShadowUpdateTests
{
    private static RenderQuality Quality(int interval = 1, float lightStep = 0, float animated = 0) =>
        new(DeviceClass.Desktop, 4, 2048, 4, 6, 2, AmbientOcclusionQuality.High, false, null)
        { ShadowCascadeInterval = interval, ShadowLightStep = lightStep, DynamicShadowDistance = animated };

    // Boxes along the view's depth, so every cascade has casters.
    private static (Scene Scene, Node[] Boxes) Row()
    {
        var scene = new Scene();
        var boxes = Enumerable.Range(0, 12).Select(i => scene.Add(new Node($"box{i}")
        {
            Translation = new(0, .5f, 6 - i * 6), Mesh = MeshBuilder.ToMesh("box", MeshBuilder.Box(Vector3.One))
        })).ToArray();
        return (scene, boxes);
    }

    private static OrbitCamera Camera(float alpha = MathF.PI / 2) => new() { Target = new(0, 1, 0), Radius = 10, Alpha = alpha, Beta = 1.3f, Far = 200 };

    private static uint[] Cascades(PacketReader p) =>
        ShadowCacheTests.DrawnLayers(p).Where(d => d.Target == PassGraph.CascadeLayer).Select(d => d.Layer).ToArray();

    private static Matrix4x4 GlobalsCascade(PacketReader p, int cascade)
    {
        var w = p.Words.AsSpan(FrameBuilder.HeaderWords + GlobalsLayout.Cascades + cascade * 16, 16);
        return new(w[0], w[1], w[2], w[3], w[4], w[5], w[6], w[7], w[8], w[9], w[10], w[11], w[12], w[13], w[14], w[15]);
    }

    [Fact]
    public void FarCascadesTakeTurnsWhileCastersMove()
    {
        var (scene, boxes) = Row();
        var frame = new FrameBuilder(scene, new GpuResources(scene)) { Quality = Quality(interval: 2) };
        var lighting = new SceneLighting { Environment = null };
        var camera = Camera();
        Assert.Equal([0u, 1, 2], Cascades(new PacketReader(frame.Build(camera, 1.5f, lighting))));
        var drawn = new int[3];
        for (var f = 0; f < 16; f++)
        {
            foreach (var box in boxes) box.Translation += new Vector3(.01f, 0, 0);
            var layers = Cascades(new PacketReader(frame.Build(camera, 1.5f, lighting)));
            foreach (var layer in layers) drawn[layer]++;
            // The near cascade is current in every frame, and the far ones never share a frame.
            Assert.Contains(0u, layers);
            Assert.False(layers.Contains(1u) && layers.Contains(2u));
            Assert.Equal(3 - layers.Length, frame.DeferredShadowPasses);
            Assert.Equal(new ShadowPassCounts(layers.Length, 3 - layers.Length), frame.ShadowPasses);
        }
        Assert.Equal([16, 8, 4], drawn);                       // every frame, every 2 and every 4
        // Once everything stands still, each waiting cascade is redrawn on its next turn and then nothing is.
        var after = Enumerable.Range(0, 6).SelectMany(_ => Cascades(new PacketReader(frame.Build(camera, 1.5f, lighting)))).ToArray();
        Assert.Contains(2u, after);
        Assert.All(after, layer => Assert.InRange(layer, 1u, 2u));
        Assert.Equal(after.Distinct().Count(), after.Length);
        Assert.Equal(0, frame.DeferredShadowPasses);
        Assert.Empty(Cascades(new PacketReader(frame.Build(camera, 1.5f, lighting))));
    }

    [Fact]
    public void AWaitingCascadeKeepsTheProjectionItWasDrawnWith()
    {
        var (scene, _) = Row();
        var frame = new FrameBuilder(scene, new GpuResources(scene)) { Quality = Quality(interval: 2) };
        var exact = new FrameBuilder(scene, new GpuResources(scene)) { Quality = Quality(interval: 2) };
        var lighting = new SceneLighting { Environment = null };
        var last = new Matrix4x4[3];
        var waited = 0;
        for (var f = 0; f < 12; f++)
        {
            // A slowly orbiting camera: every cascade would be refitted in every frame.
            var camera = Camera(MathF.PI / 2 + f * .004f);
            var p = new PacketReader(frame.Build(camera, 1.5f, lighting));
            var layers = Cascades(p);
            for (var c = 0; c < 3; c++)
            {
                if (layers.Contains((uint)c)) last[c] = p.ShadowPassMatrix(c);
                else waited++;
                // The pass matrix and the lookup matrix of the globals are the projection the layer holds.
                Assert.Equal(last[c], p.ShadowPassMatrix(c));
                Assert.Equal(last[c], GlobalsCascade(p, c));
            }
            Assert.Contains(0u, layers);
            // And that projection still holds the slice the camera sees now.
            exact.CascadeCache.Invalidate();
            new PacketReader(exact.Build(camera, 1.5f, lighting));
            for (var c = 1; c < 3; c++)
                Assert.True(ShadowCache.Covers(last[c], exact.CascadeSlices.Centers[c], exact.CascadeSlices.Radii[c]), $"cascade {c}, frame {f}");
        }
        Assert.True(waited >= 12, $"{waited} waits");
    }

    [Fact]
    public void ACascadeThatNoLongerCoversItsSliceIsRedrawnAtOnce()
    {
        var (scene, _) = Row();
        var frame = new FrameBuilder(scene, new GpuResources(scene)) { Quality = Quality(interval: 8) };
        var lighting = new SceneLighting { Environment = null };
        Assert.Equal(3, Cascades(new PacketReader(frame.Build(Camera(), 1.5f, lighting))).Length);
        // A small move waits (frames 2 and 3 are no far cascade's turn at this interval); a jump of the view does not.
        Assert.Equal([0u], Cascades(new PacketReader(frame.Build(Camera(MathF.PI / 2 + .002f), 1.5f, lighting))));
        var jumped = Camera(MathF.PI / 2 + 1.5f);
        jumped.Target = new(30, 1, -20);
        Assert.Equal([0u, 1, 2], Cascades(new PacketReader(frame.Build(jumped, 1.5f, lighting))));
    }

    [Fact]
    public void CoversMeansInsideTheSquareAndBeforeTheFarPlane()
    {
        var view = Matrix4x4.CreateLookAt(new Vector3(0, 50, 0), Vector3.Zero, Vector3.UnitX);
        var matrix = view * Matrix4x4.CreateOrthographic(20, 20, .01f, 60);
        Assert.True(ShadowCache.Covers(matrix, new(0, 0, 0), 9.9f));
        Assert.False(ShadowCache.Covers(matrix, new(0, 0, 0), 10.1f));
        Assert.True(ShadowCache.Covers(matrix, new(4, 0, -4), 5.9f));
        Assert.False(ShadowCache.Covers(matrix, new(4, 0, -4), 6.1f));
        Assert.False(ShadowCache.Covers(matrix, new(0, -8, 0), 3));   // past the far plane, 60 m from the light
        Assert.True(ShadowCache.Covers(matrix, new(0, -6, 0), 3));
    }

    [Fact]
    public void WithoutAnIntervalAndAStepEveryPacketIsTheSame()
    {
        // The desktop defaults of the browser renderer (interval 1, a 0.05 degree light step) against no quality at all,
        // over a sequence with moving casters and camera and a still sun.
        byte[][] Run(RenderQuality? quality)
        {
            var (scene, boxes) = Row();
            var frame = new FrameBuilder(scene, new GpuResources(scene)) { Quality = quality };
            var lighting = new SceneLighting { Environment = null };
            return Enumerable.Range(0, 8).Select(f =>
            {
                boxes[f % boxes.Length].Translation += new Vector3(.1f, 0, 0);
                return frame.Build(Camera(MathF.PI / 2 + f * .01f), 1.5f, lighting);
            }).ToArray();
        }
        var (plain, desktop) = (Run(null), Run(RenderQualityDecision.Decide(new WebGpuViewOptions(), "amd rdna-2", null)));
        for (var f = 0; f < plain.Length; f++) Assert.Equal(plain[f], desktop[f]);
    }

    [Fact]
    public void TheCascadesFollowTheLightInSteps()
    {
        int[] Run(float step, out Vector3[] shading)
        {
            var (scene, _) = Row();
            var frame = new FrameBuilder(scene, new GpuResources(scene)) { Quality = Quality(lightStep: step) };
            var lighting = new SceneLighting { Environment = null };
            var (drawn, directions) = (new List<int>(), new List<Vector3>());
            for (var f = 0; f < 12; f++)
            {
                // The sun turns about its vertical axis: 0.02 degrees of azimuth, 0.014 degrees of direction per frame.
                var angle = f * .02f * MathF.PI / 180;
                lighting.SunDirection = new Vector3(MathF.Sin(.5f + angle), -1, MathF.Cos(.5f + angle));
                var p = new PacketReader(frame.Build(Camera(), 1.5f, lighting));
                drawn.Add(Cascades(p).Length);
                var light = FrameBuilder.HeaderWords + GlobalsLayout.Lights;
                directions.Add(new Vector3(p.Words[light + 4], p.Words[light + 5], p.Words[light + 6]));
            }
            shading = [.. directions];
            return [.. drawn];
        }
        var every = Run(0, out var exact);
        var stepped = Run(.05f, out var held);
        Assert.All(every, count => Assert.Equal(3, count));
        // 0.014 degrees a frame against a step of 0.05: the cascades are refitted every fourth frame.
        Assert.Equal([3, 0, 0, 0, 3, 0, 0, 0, 3, 0, 0, 0], stepped);
        // Shading always uses the light's own direction.
        Assert.Equal(exact, held);
        Assert.NotEqual(exact[0], exact[1]);
    }

    [Fact]
    public void AnimatedCastersPastTheLimitCastNoShadowAndStaticOnesStillDo()
    {
        // 200 characters walking in rings out to 17 m, seen from 30 m.
        int ShadowInstances(float limit)
        {
            var crowd = new CrowdDemo(200);
            var camera = new OrbitCamera { Target = Vector3.Zero, Radius = 30, Beta = 1.1f, Far = 300 };
            var frame = new FrameBuilder(crowd.Scene, new GpuResources(crowd.Scene)) { Quality = Quality(animated: limit) };
            var p = new PacketReader(frame.Build(camera, 1.5f, new SceneLighting { Environment = null }));
            // Instance indices of the frame without those of the main draws: the shadow passes'.
            return p.Header(19) - p.Header(7);
        }
        var (all, roomy, some, none) = (ShadowInstances(0), ShadowInstances(500), ShadowInstances(30), ShadowInstances(5));
        Assert.Equal(all, roomy);
        Assert.True(none < some && some < all, $"{none} {some} {all}");
        Assert.Equal(0, none);
        // Static casters are not limited: the same packets with and without it.
        byte[] Static(float limit)
        {
            var (scene, _) = Row();
            var frame = new FrameBuilder(scene, new GpuResources(scene)) { Quality = Quality(animated: limit) };
            return frame.Build(Camera(), 1.5f, new SceneLighting { Environment = null });
        }
        Assert.Equal(Static(0), Static(5));
    }

    [Fact]
    public void InstancesPastTheirShadowDistanceCastNoShadowOnEitherPath()
    {
        var camera = new OrbitCamera { Target = Vector3.Zero, Radius = 30, Beta = 1.2f, Far = 400 };
        var lighting = new SceneLighting { Environment = null };
        // The CPU path: fewer shadow instances, the same main draws.
        (int Main, int Shadow) Cpu(float distance)
        {
            var scene = MeadowDemo.Create(3000, InstanceCulling.Cpu);
            scene.Nodes[0].Instances!.ShadowDistance = distance;
            var p = new PacketReader(new FrameBuilder(scene, new GpuResources(scene)).Build(camera, 1.5f, lighting));
            return (p.Header(7), p.Header(19) - p.Header(7));
        }
        var (everything, near) = (Cpu(0), Cpu(25));
        Assert.Equal(everything.Main, near.Main);
        Assert.True(near.Shadow < everything.Shadow && near.Shadow > 0, $"{near.Shadow} against {everything.Shadow}");
        // The GPU path: the set's shadow list reaches the smaller of the lighting's and the node's distance.
        float Gpu(float distance)
        {
            var scene = MeadowDemo.Create(5000);
            scene.Nodes[0].Instances!.ShadowDistance = distance;
            var p = new PacketReader(new FrameBuilder(scene, new GpuResources(scene)) { GpuCulling = true }.Build(camera, 1.5f, lighting));
            return p.Words[p.Length + 14];
        }
        Assert.Equal([lighting.ShadowDistance, 25, lighting.ShadowDistance], [Gpu(0), Gpu(25), Gpu(500)]);
    }

    [Fact]
    public void TheGrassSwayingInTheWindIsLimitedLikeAnAnimatedCaster()
    {
        float Reach(float wind, float limit)
        {
            var scene = MeadowDemo.Create(5000);
            scene.Weather.Wind.Speed = wind;
            var frame = new FrameBuilder(scene, new GpuResources(scene)) { GpuCulling = true, Quality = Quality(animated: limit) };
            var p = new PacketReader(frame.Build(new OrbitCamera { Radius = 30, Beta = 1.2f, Far = 400 }, 1.5f, new SceneLighting { Environment = null }));
            return p.Words[p.Length + 14];
        }
        Assert.Equal([80f, 80, 20], [Reach(5, 0), Reach(0, 20), Reach(5, 20)]);
    }

    [Fact]
    public void WaitingCascadesAllocateNothing()
    {
        var (scene, boxes) = Row();
        var frame = new FrameBuilder(scene, new GpuResources(scene)) { Quality = Quality(interval: 2, lightStep: .05f, animated: 30) };
        var lighting = new SceneLighting { Environment = null };
        var camera = Camera();
        long Run(int frames)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var f = 0; f < frames; f++)
            {
                boxes[f % boxes.Length].Translation += new Vector3(.01f, 0, 0);
                camera.Alpha += .001f;
                frame.BuildPacket(camera, 1.5f, lighting);
            }
            return (GC.GetAllocatedBytesForCurrentThread() - before) / frames;
        }
        Run(16);
        Assert.Equal(0, Math.Min(Run(32), Math.Min(Run(32), Run(32))));
    }

    [Fact]
    public void TheDeviceClassDecidesTheShadowUpdates()
    {
        var desktop = RenderQualityDecision.Decide(new WebGpuViewOptions(), "amd rdna-2", null);
        var mobile = RenderQualityDecision.Decide(new WebGpuViewOptions(), "arm bifrost", null);
        Assert.Equal((1, .05f, 0f), (desktop.ShadowCascadeInterval, desktop.ShadowLightStep, desktop.DynamicShadowDistance));
        Assert.Equal((2, .1f, 30f), (mobile.ShadowCascadeInterval, mobile.ShadowLightStep, mobile.DynamicShadowDistance));
        Assert.DoesNotContain("cascades every", desktop.Summary, StringComparison.Ordinal);
        Assert.Contains(", far cascades every 2 frames, animated casters within 30 m", mobile.Summary, StringComparison.Ordinal);
        var options = new WebGpuViewOptions { ShadowCascadeInterval = 99, ShadowLightStep = -1, DynamicShadowDistance = 12 };
        (options.Mobile!.ShadowCascadeInterval, options.Mobile.ShadowLightStep, options.Mobile.DynamicShadowDistance) = (0, .5f, 0);
        var (wide, small) = (RenderQualityDecision.Decide(options, "amd rdna-2", null), RenderQualityDecision.Decide(options, "arm bifrost", null));
        Assert.Equal((CascadeShadows.MaxInterval, 0f, 12f), (wide.ShadowCascadeInterval, wide.ShadowLightStep, wide.DynamicShadowDistance));
        Assert.Equal((1, .5f, 0f), (small.ShadowCascadeInterval, small.ShadowLightStep, small.DynamicShadowDistance));
        // Intervals per cascade: the first every frame, then doubling up to the cap.
        Assert.Equal([1, 2, 4, 8], Enumerable.Range(0, 4).Select(c => CascadeShadows.IntervalOf(c, 2)));
        Assert.Equal([1, 4, 8, 8], Enumerable.Range(0, 4).Select(c => CascadeShadows.IntervalOf(c, 4)));
        Assert.Equal([1, 1, 1, 1], Enumerable.Range(0, 4).Select(c => CascadeShadows.IntervalOf(c, 1)));
        // An offscreen native render is exact unless asked otherwise.
        var native = new NativeRendererOptions();
        Assert.Equal((1, 0f, 0f), (native.ShadowCascadeInterval, native.ShadowLightStep, native.DynamicShadowDistance));
    }
}

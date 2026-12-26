using System.Numerics;
using Sufficit.Graphics.Effects;
using Sufficit.Graphics.Geometry;
using static Sufficit.Graphics.WebGpu.PacketWords;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Water for the frame: the visible surfaces with their object entries, and the planar mirror of the first visible mirror
/// surface with its own culled and batched draws.
/// </summary>
internal sealed class WaterPasses(Scene source, GpuResources resources, ObjectSlots slots, DrawBatcher batcher)
{
    private readonly List<(WaterSurface Surface, int Object)> _water = [];
    private readonly List<uint> _reflectionDraws = [];
    private readonly List<DrawItem> _above = [];

    /// <summary>Visible water surfaces, each with an object entry that places its grid at the surface centre.</summary>
    internal List<(WaterSurface Surface, int Object)> Collect(Frustum frustum)
    {
        var result = _water;
        result.Clear();
        Span<float> entry = stackalloc float[FrameBuilder.ObjectWords];
        foreach (var surface in source.Water)
        {
            if (!resources.WaterMeshes.ContainsKey(surface)) continue;
            var lift = .01f;
            for (var w = 0; w < Math.Min(4, surface.Waves.Count); w++) lift += surface.Waves[w].Amplitude;
            var half = new Vector3(surface.Size.X / 2, lift, surface.Size.Y / 2);
            if (!frustum.Intersects(new BoundingBox(surface.Center - half, surface.Center + half))) continue;
            var index = slots.Slot(surface);
            entry.Clear();
            Write(entry[..16], Matrix4x4.CreateTranslation(surface.Center));
            Write(entry.Slice(16, 16), Matrix4x4.Identity);
            slots.Set(index, entry);
            result.Add((surface, index));
        }
        return result;
    }

    /// <summary>
    /// Planar mirror for the first visible mirror surface: the scene reflected about y = level, drawn from the real camera,
    /// so the reflection lines up with the screen; own culling and object ranges like the shadow pass.
    /// </summary>
    internal MirrorPass PrepareReflection(List<(WaterSurface Surface, int Object)> water, Matrix4x4 view, Matrix4x4 projection,
        Vector3 eye, List<DrawItem> items, List<uint> instances)
    {
        WaterSurface? mirror = null;
        foreach (var (surface, _) in water)
            if (surface.Mirror) { mirror = surface; break; }
        var (draws, above) = (_reflectionDraws, _above);
        draws.Clear();
        if (mirror is null) return MirrorPass.None(draws);
        var level = mirror.Center.Y;
        var reflect = Matrix4x4.CreateReflection(new Plane(0, 1, 0, -level));
        var viewProj = reflect * view * projection;
        above.Clear();
        foreach (var item in items)
            if (item.Bounds.Max.Y > level - .05f) above.Add(item);
        batcher.AddOpaqueBatches(above, Frustum.FromMatrix(viewProj), Vector3.Transform(eye, reflect), instances, draws);
        return new MirrorPass(true, viewProj, Vector3.Transform(eye, reflect), level, draws);
    }
}

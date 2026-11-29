using System.Numerics;
using Sufficit.Graphics.Effects;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    // Visible water surfaces, each with an object entry that places its grid at the surface centre.
    private List<(WaterSurface Surface, int Object)> CollectWater(Frustum frustum)
    {
        var result = new List<(WaterSurface, int)>();
        Span<float> entry = stackalloc float[ObjectWords];
        foreach (var surface in _source.Water)
        {
            if (!_resources.WaterMeshes.ContainsKey(surface)) continue;
            var lift = surface.Waves.Take(4).Sum(w => w.Amplitude) + .01f;
            var half = new Vector3(surface.Size.X / 2, lift, surface.Size.Y / 2);
            if (!frustum.Intersects(new BoundingBox(surface.Center - half, surface.Center + half))) continue;
            var index = _slots.Slot(surface);
            entry.Clear();
            Write(entry[..16], Matrix4x4.CreateTranslation(surface.Center));
            Write(entry.Slice(16, 16), Matrix4x4.Identity);
            _slots.Set(index, entry);
            result.Add((surface, index));
        }
        return result;
    }

    // Planar mirror for the first visible mirror surface: the scene reflected about y = level, drawn from the real camera,
    // so the reflection lines up with the screen; own culling and object ranges like the shadow pass.
    private Reflection PrepareReflection(List<(WaterSurface Surface, int Object)> water, Matrix4x4 view, Matrix4x4 projection,
        Vector3 eye, List<Item> items, List<uint> instances)
    {
        var mirror = water.Select(w => w.Surface).FirstOrDefault(w => w.Mirror);
        if (mirror is null) return Reflection.None;
        var level = mirror.Center.Y;
        var reflect = Matrix4x4.CreateReflection(new Plane(0, 1, 0, -level));
        var viewProj = reflect * view * projection;
        var draws = new List<uint>();
        var above = items.Where(i => i.Bounds.Max.Y > level - .05f).ToList();
        AddOpaqueBatches(above, Frustum.FromMatrix(viewProj), instances, draws);
        return new Reflection(true, viewProj, Vector3.Transform(eye, reflect), level, draws);
    }
}

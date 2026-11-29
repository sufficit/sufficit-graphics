using System.Numerics;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    // Appends one shadow pass's casters (culled by its frustum, batched by masked material and mesh) and returns its draw count.
    private uint AddShadowPass(List<Item> items, Matrix4x4 matrix, PointShadow? point, List<uint> instances, List<uint> shadowDraws)
    {
        var frustum = Frustum.FromMatrix(matrix);
        var casters = _sorted;
        casters.Clear();
        foreach (var item in items)
            if (!item.Blend && CastsShadow(item.Node, item.Primitive) && frustum.Intersects(item.Bounds) && (point is null || !IsFixture(item, point)))
                casters.Add(item);
        casters.Sort(static (a, b) => ShadowKey(a) != ShadowKey(b) ? ShadowKey(a) - ShadowKey(b) : a.Mesh - b.Mesh);
        var before = shadowDraws.Count;
        foreach (var (start, count) in Runs(casters, static (a, b) => ShadowKey(a) == ShadowKey(b) && a.Mesh == b.Mesh))
        {
            var first = AddInstances(casters, start, count, instances);
            var masked = ShadowKey(casters[start]) >= 0;
            AddDraw(shadowDraws, masked ? 1u : 0u, (uint)casters[start].Mesh, (uint)Math.Max(0, ShadowKey(casters[start])), first, (uint)count);
        }
        return (uint)((shadowDraws.Count - before) / ShadowDrawWords);
    }

    // Sorts the opaque items inside the frustum by (pipeline, material, mesh) and emits one instanced draw per run.
    private void AddOpaqueBatches(List<Item> items, Frustum frustum, List<uint> instances, List<uint> draws)
    {
        var opaque = _sorted;
        opaque.Clear();
        foreach (var item in items) if (!item.Blend && frustum.Intersects(item.Bounds)) opaque.Add(item);
        opaque.Sort(static (a, b) => a.Pipeline != b.Pipeline ? a.Pipeline - b.Pipeline : a.Material != b.Material ? a.Material - b.Material : a.Mesh - b.Mesh);
        foreach (var (start, count) in Runs(opaque, static (a, b) => a.Pipeline == b.Pipeline && a.Material == b.Material && a.Mesh == b.Mesh))
        {
            var key = opaque[start];
            var first = AddInstances(opaque, start, count, instances);
            AddDraw(draws, (uint)key.Pipeline, (uint)key.Mesh, (uint)key.Material, first, (uint)count);
        }
    }
}

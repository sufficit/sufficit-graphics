using System.Numerics;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    // Appends one shadow pass's casters (culled by its frustum, batched by masked material and mesh) and returns its draw count.
    // The casters come from the part table already in batch order (shadow key, mesh), so nothing is sorted per pass.
    private uint AddShadowPass(Matrix4x4 matrix, PointShadow? point, List<uint> instances, List<uint> shadowDraws)
    {
        var frustum = Frustum.FromMatrix(matrix);
        var casters = _sorted;
        casters.Clear();
        foreach (var item in _shadowOrder)
            if (item.Visible && frustum.Intersects(item.Bounds) && (point is null || !IsFixture(item, point)))
                casters.Add(item);
        var before = shadowDraws.Count;
        foreach (var (start, count) in Runs(casters, static (a, b) => a.ShadowKey == b.ShadowKey && a.Mesh == b.Mesh))
        {
            var first = AddInstances(casters, start, count, instances);
            var key = casters[start].ShadowKey;
            AddDraw(shadowDraws, key >= 0 ? 1u : 0u, (uint)casters[start].Mesh, (uint)Math.Max(0, key), first, (uint)count);
        }
        return (uint)((shadowDraws.Count - before) / ShadowDrawWords);
    }

    // Emits one instanced draw per run of equal (pipeline, material, mesh) among the opaque items inside the frustum. The
    // items arrive in that order (the part table is sorted by it), so filtering keeps the runs together.
    private void AddOpaqueBatches(List<Item> items, Frustum frustum, List<uint> instances, List<uint> draws)
    {
        var opaque = _sorted;
        opaque.Clear();
        foreach (var item in items) if (!item.Blend && frustum.Intersects(item.Bounds)) opaque.Add(item);
        foreach (var (start, count) in Runs(opaque, static (a, b) => a.Pipeline == b.Pipeline && a.Material == b.Material && a.Mesh == b.Mesh))
        {
            var key = opaque[start];
            var first = AddInstances(opaque, start, count, instances);
            AddDraw(draws, (uint)key.Pipeline, (uint)key.Mesh, (uint)key.Material, first, (uint)count);
        }
    }
}

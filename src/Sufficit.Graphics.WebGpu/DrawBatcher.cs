using System.Numerics;
using Sufficit.Graphics.Geometry;
using static Sufficit.Graphics.WebGpu.PacketWords;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Culling and batching: filters posed items by a frustum and turns runs of equal draws into instanced draws (opaque by
/// pipeline, material and mesh; shadow casters by masked material and mesh), and sorts blended items back to front. The
/// item lists arrive in batch order (<see cref="PartTable"/>), so filtering keeps the runs together and no item is
/// sorted per frame except the blended ones; opaque draws are ordered as whole runs.
/// </summary>
internal sealed class DrawBatcher(PartTable table)
{
    private readonly List<DrawItem> _sorted = [];
    private readonly List<(int Start, int Count)> _runs = [];
    private readonly List<(float Group, int Pipeline, float Reach, int Start, int Count)> _order = [];

    /// <summary>
    /// Instances drawn by the opaque and blended draws of the frame, counted from the draw list (indirect draws of GPU-culled
    /// sets are counted on the GPU only and left out).
    /// </summary>
    internal static int InstancesDrawn(List<uint> draws)
    {
        var drawn = 0;
        for (var d = 0; d < draws.Count; d += FrameBuilder.DrawWords)
            if (draws[d + 4] != GpuInstanceSets.Indirect) drawn += (int)draws[d + 4];
        return drawn;
    }

    /// <summary>
    /// Emits one instanced draw per run of equal (pipeline, material, mesh) among the opaque items inside the frustum.
    /// Pipelines stay grouped; the groups, and the draws of each group, go from the nearest to the farthest, so the depth
    /// test rejects hidden pixels before they are shaded.
    /// </summary>
    internal void AddOpaqueBatches(List<DrawItem> items, Frustum frustum, Vector3 eye, List<uint> instances, List<uint> draws)
    {
        var opaque = _sorted;
        opaque.Clear();
        _order.Clear();
        foreach (var item in items) if (!item.Blend && frustum.Intersects(item.Bounds)) opaque.Add(item);
        foreach (var (start, count) in Runs(opaque, static (a, b) => a.Pipeline == b.Pipeline && a.Material == b.Material && a.Mesh == b.Mesh))
        {
            var reach = float.PositiveInfinity;
            for (var i = start; i < start + count; i++) reach = Math.Min(reach, Reach(opaque[i].Bounds, eye));
            _order.Add((reach, opaque[start].Pipeline, reach, start, count));
        }
        // The runs of one pipeline are consecutive: each takes the reach of the nearest one as its group.
        for (var i = 0; i < _order.Count;)
        {
            var (end, nearest) = (i, float.PositiveInfinity);
            for (; end < _order.Count && _order[end].Pipeline == _order[i].Pipeline; end++) nearest = Math.Min(nearest, _order[end].Reach);
            for (; i < end; i++) _order[i] = _order[i] with { Group = nearest };
        }
        // Start breaks the ties, so the packet stays deterministic.
        _order.Sort(static (a, b) => a.Group != b.Group ? a.Group.CompareTo(b.Group)
            : a.Pipeline != b.Pipeline ? a.Pipeline - b.Pipeline
            : a.Reach != b.Reach ? a.Reach.CompareTo(b.Reach) : a.Start - b.Start);
        foreach (var (_, _, _, start, count) in _order)
        {
            var key = opaque[start];
            var first = AddInstances(opaque, start, count, instances);
            AddDraw(draws, (uint)key.Pipeline, (uint)key.Mesh, (uint)key.Material, first, (uint)count);
        }
    }

    /// <summary>
    /// Distance from the eye to the far side of the bounding sphere: a sky dome or a ground around the eye covers little of
    /// what stands inside it, so it comes after.
    /// </summary>
    private static float Reach(BoundingBox bounds, Vector3 eye) => Vector3.Distance(bounds.Center, eye) + bounds.Size.Length() * .5f;

    /// <summary>
    /// Emits one draw per blended item inside the frustum, farthest first (view space looks down -Z); equal depths keep
    /// slot order, so the packet stays deterministic. Returns whether any blended item is transmissive (culled or not).
    /// </summary>
    internal bool AddBlended(List<DrawItem> items, Frustum frustum, List<uint> instances, List<uint> draws)
    {
        var (blended, transmissive) = (_sorted, false);
        blended.Clear();
        foreach (var item in items)
        {
            if (!item.Blend) continue;
            transmissive |= item.Primitive.Material?.TransmissionFactor > 0;
            if (frustum.Intersects(item.Bounds)) blended.Add(item);
        }
        blended.Sort(static (a, b) => a.Depth != b.Depth ? a.Depth.CompareTo(b.Depth) : a.Slot - b.Slot);
        foreach (var item in blended)
        {
            var first = (uint)instances.Count;
            instances.Add((uint)item.Slot);
            AddDraw(draws, (uint)item.Pipeline, (uint)item.Mesh, (uint)item.Material, first, 1);
        }
        return transmissive;
    }

    /// <summary>
    /// Appends one shadow pass's casters (culled by its frustum, batched by masked material and mesh) and returns its draw
    /// count. A point light's own fixture does not cast.
    /// </summary>
    internal uint AddShadowPass(Matrix4x4 matrix, PointShadow? point, List<uint> instances, List<uint> shadowDraws)
    {
        var frustum = Frustum.FromMatrix(matrix);
        var casters = _sorted;
        casters.Clear();
        foreach (var item in table.ShadowOrder)
            if (item.Visible && !item.ShadowFar && !item.AnimatedFar && frustum.Intersects(item.Bounds)
                && (point is null || !PointShadowPlanner.IsFixture(item, point)))
                casters.Add(item);
        var before = shadowDraws.Count;
        foreach (var (start, count) in Runs(casters, static (a, b) => a.ShadowKey == b.ShadowKey && a.ShadowMesh == b.ShadowMesh))
        {
            var first = AddInstances(casters, start, count, instances);
            var key = casters[start].ShadowKey;
            AddDraw(shadowDraws, key >= 0 ? 1u : 0u, (uint)casters[start].ShadowMesh, (uint)Math.Max(0, key), first, (uint)count);
        }
        return (uint)((shadowDraws.Count - before) / FrameBuilder.ShadowDrawWords);
    }

    /// <summary>
    /// Marks the animated casters (skinned, morphed, or swaying while the wind blows) whose bounds are centred farther than
    /// <paramref name="distance"/> metres from <paramref name="eye"/>: they are left out of the shadow passes
    /// (<see cref="RenderQuality.DynamicShadowDistance"/>, C32). Static casters keep casting: their maps are cached.
    /// </summary>
    internal static void LimitAnimatedCasters(List<DrawItem> items, Vector3 eye, float distance, bool windy)
    {
        var limit = distance * distance;
        foreach (var item in items)
        {
            var wind = item.Wind;
            var animated = item.Skinned || item.MorphOffset >= 0 || (windy && (wind.X > 0 || wind.W > 0));
            item.AnimatedFar = animated && Vector3.DistanceSquared(item.Bounds.Center, eye) > limit;
        }
    }

    /// <summary>A scratch list for one batching step at a time (the transmissive casters of a pass, for example).</summary>
    internal List<DrawItem> Scratch()
    {
        _sorted.Clear();
        return _sorted;
    }

    /// <summary>Consecutive runs of items that compare equal. The list is reused by the next call.</summary>
    internal List<(int Start, int Count)> Runs(List<DrawItem> sorted, Func<DrawItem, DrawItem, bool> same)
    {
        var runs = _runs;
        runs.Clear();
        for (var i = 0; i < sorted.Count;)
        {
            var j = i + 1;
            while (j < sorted.Count && same(sorted[i], sorted[j])) j++;
            runs.Add((i, j - i));
            i = j;
        }
        return runs;
    }

    /// <summary>Appends the slots of a run of items to the instance index list and returns the first index (the draw's firstInstance).</summary>
    internal static uint AddInstances(List<DrawItem> sorted, int start, int count, List<uint> instances)
    {
        var first = (uint)instances.Count;
        for (var i = start; i < start + count; i++) instances.Add((uint)sorted[i].Slot);
        return first;
    }
}

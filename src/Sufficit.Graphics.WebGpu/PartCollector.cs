using System.Numerics;
using System.Runtime.CompilerServices;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Poses the visible parts for a frame: model and normal matrices, world bounds, view depth, joints of skinned nodes and the
/// wind of plants. Instances and parts of nodes that did not move keep the pose of the last frame.
/// </summary>
internal sealed class PartCollector(FrameScene scene, PartTable table)
{
    private readonly List<DrawItem> _items = [];
    // Per-node scratch for the frame: joint offset of skinned nodes already written (-1: not yet).
    private int[] _jointOffsetOf = [];
    private readonly Dictionary<Node, (float Base, float Top, float Response)> _plants = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// The visible parts in the table's order, posed for this frame. Joint matrices of skinned nodes are appended to
    /// <paramref name="joints"/>; <paramref name="sceneBounds"/> encloses every shadow caster.
    /// </summary>
    // Hot per-frame loop: compile fully optimized up front (no tiering/OSR, see the local below).
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal List<DrawItem> Collect(Matrix4x4 view, List<Matrix4x4> joints, out BoundingBox sceneBounds)
    {
        var items = _items;
        items.Clear();
        var casterBounds = BoundingBox.Empty;
        if (_jointOffsetOf.Length != scene.Order.Length) _jointOffsetOf = new int[scene.Order.Length];
        Array.Fill(_jointOffsetOf, -1);
        var (visibleArray, movedArray, worldArray) = (scene.VisibleArray, scene.MovedArray, scene.WorldArray);
        foreach (var part in table.Parts)
        {
            var nodeIndex = part.NodeIndex;
            part.Visible = visibleArray[nodeIndex];
            if (!part.Visible)
            {
                // A hidden part may move without being written: rebuild its pose and entry when it shows again.
                (part.Posed, part.Written) = (false, false);
                continue;
            }
            var node = part.Node;
            var moved = movedArray[nodeIndex];
            if (part.Instance >= 0)
            {
                // Instances keep their pose while neither the node nor the instance moved: a large static set costs a
                // depth per instance per frame, not two matrix products and a bounds transform.
                moved |= part.RefreshInstance(node.Instances!);
                part.Moved = moved || !part.Posed;
                if (!part.Moved && node.Skin is null)
                {
                    if (part.Casts) casterBounds = casterBounds.Include(part.Bounds);
                    (part.Depth, part.Wind) = (Vector3.Transform(part.Model.Translation, view).Z, default);
                    items.Add(part);
                    continue;
                }
            }
            else part.Moved = moved;
            var model = worldArray[nodeIndex];
            var inverse = scene.InverseAt(nodeIndex);
            var nodeInverse = inverse;
            if (part.Instance >= 0)
            {
                model = part.InstanceMatrix * model;
                inverse = inverse * part.InstanceInverse;
                part.Posed = true;
            }
            var skinned = node.Skin is { Joints.Count: > 0 };
            var jointOffset = 0u;
            var bounds = default(BoundingBox);
            if (skinned)
            {
                // A skinned node's joints are written once, by its first part this frame.
                if (_jointOffsetOf[nodeIndex] < 0)
                {
                    _jointOffsetOf[nodeIndex] = joints.Count;
                    for (var j = 0; j < node.Skin!.Joints.Count; j++) joints.Add(node.Skin.InverseBind(j) * scene.World(node.Skin.Joints[j]) * nodeInverse);
                }
                jointOffset = (uint)_jointOffsetOf[nodeIndex];
                bounds = SkinnedBounds(node);
                // An instanced skinned mesh: the posed bounds go back to the node's space and out through the instance.
                if (part.Instance >= 0) bounds = bounds.Transform(nodeInverse * model);
            }
            else
            {
                // Keep the temporary in a local: calling Transform on the returned struct directly crashed .NET 10
                // tier-1 code compiled through on-stack replacement (Release, AccessViolationException).
                var local = part.LocalBounds;
                bounds = local.Transform(model);
            }
            if (part.Casts) casterBounds = casterBounds.Include(bounds);
            (part.Model, part.Normal, part.JointOffset, part.Skinned) = (model, Matrix4x4.Transpose(inverse), jointOffset, skinned);
            (part.Bounds, part.Depth, part.Wind) = (bounds, Vector3.Transform(model.Translation, view).Z, default);
            items.Add(part);
        }
        sceneBounds = casterBounds;
        AssignWind(items);
        return items;
    }

    // Plants bend as one: every item of the same root shares the root's base height, total height and strongest response.
    private void AssignWind(List<DrawItem> items)
    {
        var plants = _plants;
        plants.Clear();
        foreach (var item in items)
        {
            var response = item.Primitive.Material?.WindResponse ?? 0;
            if (response <= 0) continue;
            var root = item.Root;
            var top = item.Bounds.Max.Y;
            plants[root] = plants.TryGetValue(root, out var p)
                ? (Math.Min(p.Base, item.Bounds.Min.Y), Math.Max(p.Top, top), Math.Max(p.Response, response))
                : (item.Bounds.Min.Y, top, response);
        }
        if (plants.Count == 0) return;
        foreach (var item in items)
        {
            if (plants.TryGetValue(item.Root, out var plant))
                item.Wind = new Vector4(plant.Response, plant.Base, Math.Max(.01f, plant.Top - plant.Base), item.Primitive.Material?.WindResponse ?? 0);
        }
    }

    // Joint positions approximate a skinned mesh's extent; padded by the bind-pose size for the flesh around bones.
    private BoundingBox SkinnedBounds(Node node)
    {
        var box = BoundingBox.Empty;
        foreach (var joint in node.Skin!.Joints) box = box.Include(scene.World(joint).Translation);
        var pad = node.Mesh!.Primitives.Aggregate(BoundingBox.Empty, (b, p) => b.Include(table.LocalBounds(p))).Size.Length() * .15f;
        return box.IsEmpty ? box : new BoundingBox(box.Min - new Vector3(pad), box.Max + new Vector3(pad));
    }
}

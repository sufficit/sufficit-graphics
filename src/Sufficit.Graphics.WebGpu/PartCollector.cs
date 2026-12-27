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
    // Crowd palette blocks written this frame (NodeInstances.Poses) and their joint offsets.
    private readonly List<(InstancePoses Poses, uint Offset)> _poseBlocks = [];
    // Plants by root and instance: each instance of an instanced plant bends from its own base.
    private readonly Dictionary<(Node Root, int Instance), (float Base, float Top, float Response)> _plants = new(PlantKey.Instance);

    /// <summary>
    /// The visible parts in the table's order, posed for this frame. Joint matrices of skinned nodes are appended to
    /// <paramref name="joints"/>; <paramref name="sceneBounds"/> encloses every shadow caster. Instances farther from
    /// <paramref name="eye"/> than <see cref="NodeInstances.DrawDistance"/> are left out and those in the fade band shrink
    /// (<see cref="NodeInstances.Fade"/>).
    /// </summary>
    // Hot per-frame loop: compile fully optimized up front (no tiering/OSR, see the local below).
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal List<DrawItem> Collect(Matrix4x4 view, List<Matrix4x4> joints, out BoundingBox sceneBounds, Vector3 eye)
    {
        var items = _items;
        items.Clear();
        var casterBounds = BoundingBox.Empty;
        if (_jointOffsetOf.Length != scene.Order.Length) _jointOffsetOf = new int[scene.Order.Length];
        Array.Fill(_jointOffsetOf, -1);
        _poseBlocks.Clear();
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
            InstancePoses? poses = null;
            if (part.Instance >= 0)
            {
                var instances = node.Instances!;
                if (!instances.IsVisible(part.Instance))
                {
                    (part.Visible, part.Posed, part.Written) = (false, false, false);
                    continue;
                }
                // A crowd: each instance has its own joint palette (NodeInstances.Poses), at a fixed place in its block.
                if (instances.Poses is { } palettes && node.Skin is { } instanceSkin && palettes.JointCount == instanceSkin.Joints.Count)
                    poses = palettes;
                // Instances keep their pose while neither the node nor the instance moved: a large static set costs a
                // depth per instance per frame, not two matrix products and a bounds transform.
                moved |= part.RefreshInstance(instances);
                // NodeInstances.ShadowDistance, from the instance's origin as the GPU culling pass measures it.
                part.ShadowFar = instances.ShadowDistance > 0
                    && Vector3.Distance(Vector3.Transform(part.InstanceMatrix.Translation, worldArray[nodeIndex]), eye) >= instances.ShadowDistance;
                // Draw distance and fade (NodeInstances.DrawDistance): measured from the instance's origin, as the GPU
                // culling pass does, so both paths draw the same instances at the same scale.
                var fade = 1f;
                if (instances.DrawDistance > 0)
                {
                    var origin = Vector3.Transform(part.InstanceMatrix.Translation, worldArray[nodeIndex]);
                    var distance = Vector3.Distance(origin, eye);
                    if (distance >= instances.DrawDistance)
                    {
                        (part.Visible, part.Posed, part.Written) = (false, false, false);
                        continue;
                    }
                    fade = instances.Fade(distance);
                }
                if (fade != part.Fade) (part.Fade, part.Posed) = (fade, false);
                part.Moved = moved || !part.Posed;
                if (!part.Moved && (node.Skin is null || poses is not null))
                {
                    if (poses is not null) (part.JointOffset, part.Skinned) = (PoseBlock(poses, joints) + (uint)(part.Instance * poses.JointCount), true);
                    if (part.Casts) casterBounds = casterBounds.Include(part.Bounds);
                    (part.Depth, part.Wind) = (Vector3.Transform(part.Model.Translation, view).Z, default);
                    items.Add(part);
                    continue;
                }
            }
            else
            {
                part.Moved = moved;
                // A still node without a skin keeps its matrices and bounds: only the depth follows the camera.
                if (!moved && part.Posed && node.Skin is null)
                {
                    if (part.Casts) casterBounds = casterBounds.Include(part.Bounds);
                    (part.Depth, part.Wind) = (Vector3.Transform(part.Model.Translation, view).Z, default);
                    items.Add(part);
                    continue;
                }
            }
            var model = worldArray[nodeIndex];
            var inverse = scene.InverseAt(nodeIndex);
            var nodeInverse = inverse;
            if (part.Instance >= 0)
            {
                model = part.InstanceMatrix * model;
                if (part.Fade < 1) model = Shrink(model, part.Fade);
                inverse = inverse * part.InstanceInverse;
            }
            // A skinned node drawn once follows its joints every frame, and must be posed again if it loses its skin.
            part.Posed = part.Instance >= 0 || node.Skin is null;
            var skinned = node.Skin is { Joints.Count: > 0 };
            var jointOffset = 0u;
            var bounds = default(BoundingBox);
            if (poses is not null)
            {
                jointOffset = PoseBlock(poses, joints) + (uint)(part.Instance * poses.JointCount);
                // Bounds that enclose every pose, through the instance: no joint is read per frame.
                var posed = poses.Bounds.IsEmpty ? part.LocalBounds : poses.Bounds;
                bounds = posed.Transform(model);
            }
            else if (skinned)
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

    // Offset of a crowd's palettes in this frame's joints: appended whole when its first visible part asks, so every
    // instance keeps the same place in the block and its object entry does not change while it stands still.
    private uint PoseBlock(InstancePoses poses, List<Matrix4x4> joints)
    {
        foreach (var (owner, offset) in _poseBlocks) if (ReferenceEquals(owner, poses)) return offset;
        var start = (uint)joints.Count;
        joints.AddRange(poses.Matrices);
        _poseBlocks.Add((poses, start));
        return start;
    }

    // Scales the linear part of a model matrix about its origin (the fade of NodeInstances.Fade).
    private static Matrix4x4 Shrink(Matrix4x4 m, float s) => new(
        m.M11 * s, m.M12 * s, m.M13 * s, m.M14,
        m.M21 * s, m.M22 * s, m.M23 * s, m.M24,
        m.M31 * s, m.M32 * s, m.M33 * s, m.M34,
        m.M41, m.M42, m.M43, m.M44);

    // Plants bend as one: every item of the same root (and instance) shares the root's base height, total height and strongest response.
    private void AssignWind(List<DrawItem> items)
    {
        var plants = _plants;
        plants.Clear();
        foreach (var item in items)
        {
            var response = item.Primitive.Material?.WindResponse ?? 0;
            if (response <= 0) continue;
            var root = (item.Root, item.Instance);
            var top = item.Bounds.Max.Y;
            plants[root] = plants.TryGetValue(root, out var p)
                ? (Math.Min(p.Base, item.Bounds.Min.Y), Math.Max(p.Top, top), Math.Max(p.Response, response))
                : (item.Bounds.Min.Y, top, response);
        }
        if (plants.Count == 0) return;
        foreach (var item in items)
        {
            if (plants.TryGetValue((item.Root, item.Instance), out var plant))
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

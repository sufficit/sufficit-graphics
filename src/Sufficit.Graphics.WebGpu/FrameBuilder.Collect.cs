using System.Numerics;
using System.Runtime.CompilerServices;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    // Hot per-frame loops: compile fully optimized up front (no tiering/OSR, see Collect).
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private List<Item> Collect(Matrix4x4 view, List<Matrix4x4> joints, out BoundingBox sceneBounds)
    {
        var items = _items;
        items.Clear();
        var casterBounds = BoundingBox.Empty;
        Array.Fill(_jointOffsetOf, -1);
        foreach (var part in _parts)
        {
            var nodeIndex = part.NodeIndex;
            part.Visible = _visibleArray[nodeIndex];
            if (!part.Visible)
            {
                // A hidden part may move without being written: rebuild its pose and entry when it shows again.
                (part.Posed, part.Written) = (false, false);
                continue;
            }
            var node = part.Node;
            var moved = _movedArray[nodeIndex];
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
            var model = _worldArray[nodeIndex];
            var inverse = InverseAt(nodeIndex);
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
                    for (var j = 0; j < node.Skin!.Joints.Count; j++) joints.Add(node.Skin.InverseBind(j) * World(node.Skin.Joints[j]) * nodeInverse);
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
}

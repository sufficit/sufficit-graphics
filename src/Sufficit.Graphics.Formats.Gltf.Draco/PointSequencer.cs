// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Order in which an attribute decoder visits the points (Draco <c>PointsSequencer</c>).</summary>
internal abstract class PointSequencer
{
    public abstract List<int> GenerateSequence();

    /// <summary>Sets the point-to-value mapping of an attribute decoded in this order.</summary>
    public abstract void UpdatePointToValueMapping(PointAttribute attribute);
}

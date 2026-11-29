// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Points in index order with an identity mapping (sequential meshes).</summary>
internal sealed class LinearSequencer(int points) : PointSequencer
{
    public override List<int> GenerateSequence()
    {
        if (points < 0) throw new DracoException("Negative point count.");
        return Enumerable.Range(0, points).ToList();
    }

    public override void UpdatePointToValueMapping(PointAttribute attribute) => attribute.PointToValue = null;
}

using System.Numerics;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.Effects;

public static partial class FoliageResponse
{
    /// <summary>
    /// Samples the first surface a vertical drop hits at each cell of an evenly spaced world-space grid.
    /// Only contacts on the provided foliage primitives are returned. Other geometry still shelters them.
    /// Contacts describe base triangles and include a small vertical offset for an overlay.
    /// </summary>
    public static Vector3[] SampleRainContacts(Scene scene, BoundingBox bounds, IReadOnlySet<MeshPrimitive> foliage)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(foliage);
        if (bounds.IsEmpty || foliage.Count == 0) return [];
        var contacts = new List<Vector3>();
        var lift = Vector3.UnitY * (Math.Max(bounds.Size.Y, .01f) * .005f);
        const int cells = 8;
        for (var z = 0; z < cells; z++)
        for (var x = 0; x < cells; x++)
        {
            var start = new Vector3(bounds.Min.X + bounds.Size.X * (x + .5f) / cells,
                bounds.Max.Y + .01f, bounds.Min.Z + bounds.Size.Z * (z + .5f) / cells);
            if (scene.Raycast(new Ray(start, -Vector3.UnitY)) is { } hit && foliage.Contains(hit.Primitive))
                contacts.Add(hit.Point + lift);
        }
        return [.. contacts];
    }

    /// <summary>Moves the material wetness on a 0 to 1 scale using rates per second.</summary>
    public static float AdvanceWetness(float wetness, float rainfall, float elapsed, float wettingRate, float dryingRate, float limit = 1)
    {
        var rain = Math.Clamp(rainfall, 0, 1);
        return Math.Clamp(wetness + Math.Max(0, elapsed) * (rain * wettingRate - (1 - rain) * dryingRate), 0, limit);
    }
}

using System.Numerics;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.Viewer;

/// <summary>
/// Configurator helpers for the viewer: the <c>variant=</c> query (a material variant by name or index) and
/// <c>annotations=1</c>, which anchors hotspots on any model by casting rays at it from a few directions.
/// </summary>
internal static class ConfiguratorDemo
{
    // Probes: name, where the ray aims as fractions of the half extents from the centre, and where it comes from.
    private static readonly (string Name, Vector3 Aim, Vector3 Direction)[] Probes =
    [
        ("Front left", new(-.5f, 0, 0), Vector3.UnitZ), ("Front right", new(.5f, 0, 0), Vector3.UnitZ),
        ("Top", new(0, 0, 0), Vector3.UnitY), ("Right side", new(0, -.3f, 0), Vector3.UnitX), ("Back", new(0, 0, 0), -Vector3.UnitZ)
    ];

    /// <summary>Selects the variant named or numbered <paramref name="variant"/>; returns false when there is none.</summary>
    public static bool SelectVariant(Scene scene, string variant)
    {
        if (scene.SelectVariant(variant)) return true;
        if (!int.TryParse(variant, out var index) || index < 0 || index >= scene.MaterialVariants.Count) return false;
        scene.SelectVariant(index);
        return true;
    }

    /// <summary>
    /// Adds an annotation where a ray from each probe first hits the model, anchored to the node that was hit with the
    /// surface normal (so it hides on the far side).
    /// </summary>
    public static int Annotate(Scene scene)
    {
        var bounds = scene.ComputeBounds();
        if (bounds.IsEmpty) return 0;
        var radius = bounds.Size.Length();
        foreach (var (name, aim, direction) in Probes)
        {
            var target = bounds.Center + aim * bounds.Size * .5f;
            if (scene.Raycast(new Ray(target + direction * radius, -direction)) is { } hit)
                scene.Annotations.Add(Annotation.FromHit(name, hit));
        }
        return scene.Annotations.Count;
    }
}

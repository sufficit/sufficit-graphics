using System.Numerics;

namespace Sufficit.Graphics.Assets;

public sealed partial class EnvironmentMap
{
    /// <summary>
    /// Procedural neutral studio: a grey room with rectangular softboxes (overhead, key, fill, rim and two strips), in
    /// the spirit of model-viewer's neutral lighting and three.js's RoomEnvironment. Linear radiance; neutral white
    /// balance. Calibrated so a white Lambertian surface reads about 1.3 facing up and 0.6 sideways, leaving room for a
    /// sun. The softboxes are small and their edges soft, so glossy curved surfaces show compact studio highlights
    /// rather than large blobs that swim as the camera orbits.
    /// </summary>
    public static EnvironmentMap Neutral(int width = 512, int height = 256)
    {
        var rgb = new float[width * height * 3];
        var map = new EnvironmentMap(width, height, rgb) { Name = "neutral" };
        var panels = NeutralPanels();
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var d = map.Direction(x, y);
                // Room: darker floor, mid-grey walls, lighter ceiling, with one continuous gradient (no seam at the horizon).
                var t = SmoothStep(-.35f, .6f, d.Y);
                var value = .23f + .36f * t;
                foreach (var panel in panels) value += panel.Radiance * panel.Coverage(d);
                var i = (y * width + x) * 3;
                rgb[i] = rgb[i + 1] = rgb[i + 2] = value;
            }
        return map;
    }

    private static NeutralPanel[] NeutralPanels() =>
    [
        new(new(0, 1, .12f), new(1, 0, 0), .32f, .18f, 10f),        // overhead
        new(new(.8f, .38f, .55f), new(0, 1, 0), .1f, .2f, 9f),      // key, front right
        new(new(-.85f, .28f, .42f), new(0, 1, 0), .09f, .17f, 5f),  // fill, front left
        new(new(-.3f, .45f, -.85f), new(0, 1, 0), .07f, .16f, 7f),  // rim, back left
        new(new(.75f, .1f, -.65f), new(0, 1, 0), .03f, .3f, 4.5f),  // strip, back right
        new(new(-.7f, .1f, -.1f), new(0, 1, 0), .03f, .26f, 3.5f),  // strip, left
    ];

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        var t = Math.Clamp((x - edge0) / (edge1 - edge0), 0, 1);
        return t * t * (3 - 2 * t);
    }
}

using System.Numerics;

namespace Sufficit.Graphics.Assets;

public sealed partial class EnvironmentMap
{
    /// <summary>
    /// Procedural neutral studio: a grey room with a large overhead softbox and smaller key, fill and rim
    /// panels, in the spirit of model-viewer's neutral lighting. Linear radiance; white balance is neutral.
    /// Calibrated so a white Lambertian surface reads about 1.3 facing up and 0.6 sideways, leaving room for a sun.
    /// </summary>
    public static EnvironmentMap Neutral(int width = 512, int height = 256)
    {
        var rgb = new float[width * height * 3];
        var map = new EnvironmentMap(width, height, rgb) { Name = "neutral" };
        // Softboxes: centre direction, angular half-size (radians), radiance.
        (Vector3 Direction, float Size, float Radiance)[] panels =
        [
            (Vector3.Normalize(new(0, 1, .15f)), .55f, 2.6f), // overhead
            (Vector3.Normalize(new(.8f, .45f, .6f)), .3f, 4f), // key, front right
            (Vector3.Normalize(new(-.85f, .3f, .4f)), .3f, 1.8f), // fill, front left
            (Vector3.Normalize(new(-.3f, .5f, -.85f)), .25f, 2.5f), // rim, back
        ];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var d = map.Direction(x, y);
                // Room: floor darker, walls mid grey, ceiling lighter, smooth transitions.
                var t = Math.Clamp(d.Y * .5f + .5f, 0, 1);
                var value = d.Y < 0 ? .18f + .12f * t : .3f + .25f * t * t;
                foreach (var (direction, size, radiance) in panels)
                {
                    var angle = MathF.Acos(Math.Clamp(Vector3.Dot(d, direction), -1, 1));
                    // Soft edge over 15% of the panel size.
                    var edge = Math.Clamp((size - angle) / (size * .15f), 0, 1);
                    value += radiance * edge * edge * (3 - 2 * edge);
                }
                var i = (y * width + x) * 3;
                rgb[i] = rgb[i + 1] = rgb[i + 2] = value;
            }
        return map;
    }
}

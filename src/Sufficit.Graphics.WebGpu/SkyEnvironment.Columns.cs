using System.Numerics;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class SkyEnvironment
{
    /// <summary>
    /// For each map column (azimuth φ, EnvironmentMap's convention u = atan2(z, x) / 2π + 0.5): the sky table's columns and
    /// fraction for the azimuth from the light, and the cosine of that azimuth difference. The map's columns are uniform in
    /// azimuth, so the azimuth from a light is a difference and the angle to it follows from the row's elevation: no inverse
    /// trigonometry per texel.
    /// </summary>
    private sealed class Columns(int width)
    {
        internal int[] X0 { get; } = new int[width];
        internal int[] X1 { get; } = new int[width];
        internal float[] Fx { get; } = new float[width];
        internal float[] Cos { get; } = new float[width];

        internal void Set(Vector3 light, SkyView view)
        {
            var lightAzimuth = MathF.Atan2(light.Z, light.X);
            var overhead = light.X * light.X + light.Z * light.Z < 1e-12f;
            var width = Cos.Length;
            for (var x = 0; x < width; x++)
            {
                var difference = MathF.Abs(((x + .5f) / width - .5f) * 2 * MathF.PI - lightAzimuth);
                if (difference > MathF.PI) difference = 2 * MathF.PI - difference;
                if (overhead) difference = 0;
                (X0[x], X1[x], Fx[x]) = SkyView.Cell(view.Column(difference), view.Columns);
                Cos[x] = MathF.Cos(difference);
            }
        }
    }
}

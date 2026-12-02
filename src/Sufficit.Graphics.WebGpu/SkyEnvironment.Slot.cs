using System.Numerics;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class SkyEnvironment
{
    /// <summary>
    /// One pooled map: its linear texels, the half-float texels and SH9 irradiance of its upload (remembered once, written
    /// again in place by later generations) and the map object the renderers compare by reference.
    /// </summary>
    private sealed class Slot
    {
        internal Slot(SkyDetail detail)
        {
            var (width, height) = (detail.MapWidth, detail.MapHeight);
            Rgb = new float[width * height * 3];
            Half = new byte[width * height * 8];
            Map = new EnvironmentMap(width, height, Rgb) { Name = "sky", CubeSize = detail.CubeSize };
            EnvironmentUpload.Remember(Map, Half, Irradiance, detail.SpecularLevels, detail.PrefilterSamples);
        }

        internal float[] Rgb { get; }
        internal byte[] Half { get; }
        internal Vector3[] Irradiance { get; } = new Vector3[9];
        internal EnvironmentMap Map { get; }
    }
}

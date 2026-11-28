namespace Sufficit.Graphics.Babylon;

internal static partial class BabylonPayload
{
    internal sealed record LightData(int Kind, float[] Color, float Intensity, float Range, float Inner, float Outer);
}

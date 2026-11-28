namespace Sufficit.Graphics.Babylon;

internal static partial class BabylonPayload
{
    internal sealed record NodeData(string? Name, int Parent, float[] T, float[] R, float[] S, bool Visible, int Camera, int Light);
}

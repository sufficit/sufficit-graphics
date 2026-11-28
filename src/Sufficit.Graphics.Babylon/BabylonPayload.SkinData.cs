namespace Sufficit.Graphics.Babylon;

internal static partial class BabylonPayload
{
    internal sealed record SkinData(string? Name, int[] Joints, int Root, int MeshParent, byte[] InverseBindMatrices);
}

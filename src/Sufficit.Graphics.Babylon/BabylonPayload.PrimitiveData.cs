namespace Sufficit.Graphics.Babylon;

internal static partial class BabylonPayload
{
    internal sealed record PrimitiveData(int Node, int Material, int Topology, int Skin, byte[] Positions, byte[]? Normals, byte[]? Tangents,
        byte[]? Uv0, byte[]? Uv1, byte[]? Colors, byte[]? Joints, byte[]? Weights, byte[]? Indices, string? Name);
}

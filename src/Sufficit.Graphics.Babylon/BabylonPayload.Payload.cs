namespace Sufficit.Graphics.Babylon;

internal static partial class BabylonPayload
{
    internal sealed record Payload(NodeData[] Nodes, ImageData[] Images, MaterialData[] Materials, PrimitiveData[] Primitives,
        SkinData[] Skins, CameraData[] Cameras, LightData[] Lights);
}

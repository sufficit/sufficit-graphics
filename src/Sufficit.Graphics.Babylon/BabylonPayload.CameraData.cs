namespace Sufficit.Graphics.Babylon;

internal static partial class BabylonPayload
{
    internal sealed record CameraData(int Projection, float YFov, float ZNear, float ZFar, float XMag, float YMag);
}

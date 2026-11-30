namespace Sufficit.Graphics.Tests;

internal static partial class PacketScenarios
{
    /// <summary>One frame to build: what changes before it, the camera and lighting to use, and whether to ask for every slot.</summary>
    internal sealed record Step(Action? Change = null, bool Full = false);
}

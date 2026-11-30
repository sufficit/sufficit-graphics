namespace Sufficit.Graphics.Tests;

public partial class InstancingBenchmarkTests
{
    /// <summary>One measurement: C# ms per frame still and orbiting, bytes allocated per frame, packet sizes, memory held, draws.</summary>
    private sealed record Result(double StillMs, double OrbitMs, long Bytes, int FirstPacket, int QuietPacket, long Held, int Draws);
}

using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

/// <summary>A renderer as the observable gauges see it, with fixed values.</summary>
internal sealed class FakeRendererGauges(int id, long residentBytes, int draws, int instances) : IRendererGauges
{
    public string Kind => "fake";
    public int Id => id;
    public long ResidentBytes => residentBytes;
    public int Draws => draws;
    public int Instances => instances;
}

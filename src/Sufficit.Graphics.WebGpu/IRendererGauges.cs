namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// What a live renderer exposes to the observable gauges of <see cref="WebGpuTelemetry"/>. Read only when a listener
/// collects (about once a second), from the collector's thread.
/// </summary>
internal interface IRendererGauges
{
    /// <summary><c>browser</c> or <c>native</c> (the <c>renderer</c> tag).</summary>
    string Kind { get; }

    /// <summary>Distinguishes renderers of one kind in the same process (the <c>renderer.id</c> tag).</summary>
    int Id { get; }

    /// <summary>Estimated resident GPU memory in bytes (<see cref="GpuMemory.Total"/>).</summary>
    long ResidentBytes { get; }

    /// <summary>Draw calls of the last frame.</summary>
    int Draws { get; }

    /// <summary>Instances drawn in the main pass of the last frame, after culling.</summary>
    int Instances { get; }
}

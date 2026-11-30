namespace Sufficit.Graphics;

/// <summary>
/// Names of the .NET metrics and traces Sufficit.Graphics emits. Every package creates its own <c>Meter</c> and
/// <c>ActivitySource</c> under <see cref="Name"/>, so one subscription collects all of them (OpenTelemetry
/// <c>AddMeter("Sufficit.Graphics")</c> and <c>AddSource("Sufficit.Graphics")</c>, or <c>dotnet-counters monitor
/// --counters Sufficit.Graphics</c>). Nothing is recorded while nobody listens, and per-frame instruments carry no tags,
/// so steady frames still allocate nothing.
/// </summary>
public static class GraphicsTelemetry
{
    /// <summary>The meter and activity source name: <c>Sufficit.Graphics</c>.</summary>
    public const string Name = "Sufficit.Graphics";
}

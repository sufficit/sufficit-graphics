namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// One compilation of the scene pipelines for a variant of the scene's shader features (C22 in
/// docs/activities/202612010100-mobile-performance.md).
/// The first frame after a load compiles its variant before drawing; later variants (a local light or a debug view turned
/// on, or features prepared ahead of time) compile in the background while the frame keeps drawing.
/// </summary>
/// <param name="Features">The scene's shader feature bits of the variant (header word 41 of the frame packet, or-ed with
/// the likely bits of word 42 for a variant prepared ahead of time).</param>
/// <param name="Pipelines">How many scene pipelines the variant has.</param>
/// <param name="Ms">Time from the first request to the last pipeline ready, in milliseconds.</param>
/// <param name="Background">Compiled asynchronously while drawing (false: before the first frame of a load).</param>
public sealed record PipelineCompilation(uint Features, int Pipelines, double Ms, bool Background)
{
    /// <inheritdoc />
    public override string ToString() =>
        FormattableString.Invariant($"{Pipelines} pipelines for features 0x{Features:x} in {Ms:0} ms{(Background ? " (background)" : "")}");
}

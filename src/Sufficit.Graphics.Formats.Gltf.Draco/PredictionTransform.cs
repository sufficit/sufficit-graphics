// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Combines a prediction with a correction (Draco <c>PredictionSchemeDecodingTransform</c>).</summary>
internal abstract class PredictionTransform
{
    /// <summary>When true the corrections are stored unsigned and skip the zig-zag conversion.</summary>
    public abstract bool AreCorrectionsPositive { get; }

    public virtual int QuantizationBits => -1;

    public virtual void Init(int components) { }

    public abstract void DecodeTransformData(DecoderBuffer buffer);

    /// <summary>Writes original values; <paramref name="corrections"/> and <paramref name="output"/> may be the same memory.</summary>
    public abstract void ComputeOriginalValue(ReadOnlySpan<int> predicted, ReadOnlySpan<int> corrections, Span<int> output);
}

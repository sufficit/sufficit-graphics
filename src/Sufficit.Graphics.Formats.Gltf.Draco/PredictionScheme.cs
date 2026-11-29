// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Turns corrections into values in place (Draco <c>PredictionSchemeDecoder</c>).</summary>
internal abstract class PredictionScheme(PredictionTransform transform)
{
    protected PredictionTransform Transform => transform;

    public bool AreCorrectionsPositive => transform.AreCorrectionsPositive;

    /// <summary>True when the scheme reads the quantized positions (texture coordinates and normals).</summary>
    public virtual bool NeedsPosition => false;

    public virtual void SetPosition(PointAttribute position) { }

    public virtual void SetMaxPredictedValues(int count) { }

    public virtual void DecodePredictionData(DecoderBuffer buffer) => transform.DecodeTransformData(buffer);

    /// <param name="data">Corrections on input, original values on output.</param>
    /// <param name="size">Number of integers.</param>
    /// <param name="components">Integers per value.</param>
    /// <param name="entryToPoint">Point of each value, in decoding order.</param>
    public abstract void ComputeOriginalValues(int[] data, int size, int components, int[] entryToPoint);
}

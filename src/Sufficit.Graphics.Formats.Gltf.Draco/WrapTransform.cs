// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Corrections wrapped into the value range (Draco <c>PredictionSchemeWrapDecodingTransform</c>).</summary>
internal sealed class WrapTransform : PredictionTransform
{
    private int _min, _max, _maxDifference;
    private int[] _clamped = [];

    public override bool AreCorrectionsPositive => false;

    public override void Init(int components) => _clamped = new int[components];

    public override void DecodeTransformData(DecoderBuffer buffer)
    {
        _min = buffer.ReadInt32();
        _max = buffer.ReadInt32();
        if (_min > _max) throw new DracoException("Invalid wrap transform range.");
        var difference = (long)_max - _min;
        if (difference >= int.MaxValue) throw new DracoException("Wrap transform range is too large.");
        _maxDifference = 1 + (int)difference;
    }

    public override void ComputeOriginalValue(ReadOnlySpan<int> predicted, ReadOnlySpan<int> corrections, Span<int> output)
    {
        for (var i = 0; i < _clamped.Length; i++) _clamped[i] = Math.Clamp(predicted[i], _min, _max);
        for (var i = 0; i < _clamped.Length; i++)
        {
            var value = (long)_clamped[i] + corrections[i];
            if (value > _max) value -= _maxDifference;
            else if (value < _min) value += _maxDifference;
            output[i] = (int)value;
        }
    }
}

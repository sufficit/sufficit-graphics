// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Each value predicted by the previous one (Draco <c>PredictionSchemeDeltaDecoder</c>).</summary>
internal sealed class DeltaPrediction(PredictionTransform transform) : PredictionScheme(transform)
{
    public override void ComputeOriginalValues(int[] data, int size, int components, int[] entryToPoint)
    {
        Transform.Init(components);
        Span<int> zero = stackalloc int[components];
        Transform.ComputeOriginalValue(zero, data.AsSpan(0, components), data.AsSpan(0, components));
        for (var i = components; i < size; i += components)
            Transform.ComputeOriginalValue(data.AsSpan(i - components, components), data.AsSpan(i, components), data.AsSpan(i, components));
    }
}

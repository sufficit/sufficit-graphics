// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Single parallelogram prediction (Draco <c>MeshPredictionSchemeParallelogramDecoder</c>).</summary>
internal sealed class ParallelogramPrediction(PredictionTransform transform, MeshPredictionData mesh) : PredictionScheme(transform)
{
    public override void ComputeOriginalValues(int[] data, int size, int components, int[] entryToPoint)
    {
        Transform.Init(components);
        Span<int> prediction = stackalloc int[components];
        Transform.ComputeOriginalValue(prediction, data.AsSpan(0, components), data.AsSpan(0, components));
        var count = mesh.DataToCorner.Count;
        if (count * components > size) throw new DracoException("Prediction exceeds the attribute values.");
        for (var p = 1; p < count; p++)
        {
            var offset = p * components;
            ReadOnlySpan<int> predicted = mesh.Parallelogram(p, mesh.DataToCorner[p], data, components, prediction)
                ? prediction : data.AsSpan(offset - components, components);
            Transform.ComputeOriginalValue(predicted, data.AsSpan(offset, components), data.AsSpan(offset, components));
        }
    }
}

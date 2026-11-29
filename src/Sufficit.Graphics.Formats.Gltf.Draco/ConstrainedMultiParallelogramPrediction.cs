// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>
/// Average of up to four parallelograms around a vertex, skipping those flagged as crease edges
/// (Draco <c>MeshPredictionSchemeConstrainedMultiParallelogramDecoder</c>).
/// </summary>
internal sealed class ConstrainedMultiParallelogramPrediction(PredictionTransform transform, MeshPredictionData mesh) : PredictionScheme(transform)
{
    private const int MaxParallelograms = 4;
    private readonly bool[][] _creaseEdges = new bool[MaxParallelograms][];

    public override void DecodePredictionData(DecoderBuffer buffer)
    {
        for (var i = 0; i < MaxParallelograms; i++)
        {
            var count = buffer.ReadVarUInt32();
            if (count > (uint)mesh.Table.CornerCount) throw new DracoException("Too many crease flags.");
            _creaseEdges[i] = new bool[count];
            if (count == 0) continue;
            var decoder = new RAnsBitDecoder();
            decoder.Start(buffer);
            for (var j = 0; j < count; j++) _creaseEdges[i][j] = decoder.ReadBit();
        }
        base.DecodePredictionData(buffer);
    }

    public override void ComputeOriginalValues(int[] data, int size, int components, int[] entryToPoint)
    {
        Transform.Init(components);
        var predictions = new int[MaxParallelograms * components];
        Transform.ComputeOriginalValue(predictions.AsSpan(0, components), data.AsSpan(0, components), data.AsSpan(0, components));
        var table = mesh.Table;
        Span<int> creasePosition = stackalloc int[MaxParallelograms];
        Span<int> multi = stackalloc int[components];
        var count = mesh.DataToCorner.Count;
        if (count * components > size) throw new DracoException("Prediction exceeds the attribute values.");
        for (var p = 1; p < count; p++)
        {
            var start = mesh.DataToCorner[p];
            var corner = start;
            var parallelograms = 0;
            var firstPass = true;
            while (corner >= 0)
            {
                if (mesh.Parallelogram(p, corner, data, components, predictions.AsSpan(parallelograms * components, components)) &&
                    ++parallelograms == MaxParallelograms) break;
                corner = firstPass ? table.SwingLeft(corner) : table.SwingRight(corner);
                if (corner == start) break;
                if (corner < 0 && firstPass)
                {
                    firstPass = false;
                    corner = table.SwingRight(start);
                }
            }

            var used = 0;
            if (parallelograms > 0)
            {
                multi.Clear();
                for (var i = 0; i < parallelograms; i++)
                {
                    var context = parallelograms - 1;
                    var position = creasePosition[context]++;
                    if (position >= _creaseEdges[context].Length) throw new DracoException("Crease flags exhausted.");
                    if (_creaseEdges[context][position]) continue;
                    used++;
                    for (var j = 0; j < components; j++) multi[j] = (int)((uint)multi[j] + (uint)predictions[i * components + j]);
                }
            }
            var offset = p * components;
            if (used == 0)
                Transform.ComputeOriginalValue(data.AsSpan(offset - components, components), data.AsSpan(offset, components), data.AsSpan(offset, components));
            else
            {
                for (var c = 0; c < components; c++) multi[c] /= used;
                Transform.ComputeOriginalValue(multi, data.AsSpan(offset, components), data.AsSpan(offset, components));
            }
        }
    }
}

// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Creates the prediction scheme named in the bitstream (Draco <c>CreatePredictionSchemeForDecoder</c>).</summary>
internal static class PredictionFactory
{
    private const int Parallelogram = 1, MultiParallelogram = 2, TexCoordsDeprecated = 3,
        ConstrainedMultiParallelogram = 4, TexCoordsPortable = 5, GeometricNormal = 6;

    public static PredictionScheme Create(int method, PredictionTransform transform, MeshDecoder owner, int attributeId)
    {
        if (method is MultiParallelogram or TexCoordsDeprecated)
            throw new DracoException($"Deprecated Draco prediction scheme {method} is not supported.");
        if (owner.Edgebreaker is { } edgebreaker && method is Parallelogram or ConstrainedMultiParallelogram or TexCoordsPortable or GeometricNormal)
        {
            var encoding = edgebreaker.AttributeEncoding(attributeId);
            var table = edgebreaker.AttributeCornerTable(attributeId) ?? edgebreaker.Table;
            var mesh = new MeshPredictionData(table, encoding.DataToCorner, encoding.VertexToData);
            if (transform is OctahedronTransform octahedron)
            {
                // Normals only have the geometric prediction; other methods fall back to delta like the reference.
                if (method == GeometricNormal) return new GeometricNormalPrediction(octahedron, mesh);
            }
            else
            {
                switch (method)
                {
                    case Parallelogram: return new ParallelogramPrediction(transform, mesh);
                    case ConstrainedMultiParallelogram: return new ConstrainedMultiParallelogramPrediction(transform, mesh);
                    case TexCoordsPortable: return new TexCoordsPortablePrediction(transform, mesh);
                    default: throw new DracoException("Geometric normal prediction needs the octahedron transform.");
                }
            }
        }
        return new DeltaPrediction(transform);
    }
}

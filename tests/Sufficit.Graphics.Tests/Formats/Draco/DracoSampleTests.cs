using Sufficit.Graphics.Formats.Gltf;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.Formats.Gltf.Draco;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// Decodes every Khronos glTF-Draco sample and compares it, primitive by primitive, with the uncompressed glTF variant.
// Samples come from tests/samples/fetch-samples.sh; the tests skip without them.
[Trait(TestCategory.Name, TestCategory.Samples)]
public class DracoSampleTests(ITestOutputHelper output)
{
    public static TheoryData<string> Models() =>
    [
        "Avocado", "BarramundiFish", "BoomBox", "Box", "BrainStem", "CesiumMan", "CesiumMilkTruck", "Corset", "Duck",
        "Lantern", "MorphPrimitivesTest", "RiggedFigure", "RiggedSimple", "SunglassesKhronos", "VirtualCity", "WaterBottle"
    ];

    [SkippableTheory]
    [MemberData(nameof(Models))]
    public void DracoVariantMatchesTheUncompressedModel(string model)
    {
        var draco = SampleAssets.Require("khronos", model, "glTF-Draco", $"{model}.gltf");
        var plain = SampleAssets.Require("khronos", model, "glTF", $"{model}.gltf");
        var options = new GltfReadOptions { SkipImages = true, GenerateMissingNormals = false }.UseDraco();
        var decoded = GltfReader.Load(draco, options);
        var reference = GltfReader.Load(plain, new GltfReadOptions { SkipImages = true, GenerateMissingNormals = false });

        Assert.Equal(reference.Meshes.Count, decoded.Meshes.Count);
        Assert.Equal(reference.CountTriangles(), decoded.CountTriangles());
        for (var m = 0; m < reference.Meshes.Count; m++)
        {
            Assert.Equal(reference.Meshes[m].Primitives.Count, decoded.Meshes[m].Primitives.Count);
            for (var p = 0; p < reference.Meshes[m].Primitives.Count; p++)
            {
                var a = reference.Meshes[m].Primitives[p];
                var b = decoded.Meshes[m].Primitives[p];
                // Draco quantizes positions per primitive (11 to 14 bits in these samples): allow a 10-bit step of the extent.
                var size = BoundingBox.FromPoints(a.Positions).Size;
                var tolerance = MathF.Max(size.X, MathF.Max(size.Y, size.Z)) / 1024;
                // Texture coordinates are quantized over their own range, which exceeds [0, 1] on tiled surfaces.
                var uvSize = a.TexCoords.Count > 0 ? a.TexCoords[0].Aggregate(Vector2.Zero, (m, uv) => Vector2.Max(m, Vector2.Abs(uv))) : Vector2.One;
                var uvTolerance = MathF.Max(.01f, MathF.Max(uvSize.X, uvSize.Y) / 256);
                var match = GeometryMatch.Compare(a, b, tolerance, uvTolerance);
                output.WriteLine($"{model} mesh {m} primitive {p}: {b.VertexCount} vertices ({a.VertexCount} uncompressed), {match}");
                Assert.True(match.MaxPositionError <= tolerance, $"position error {match.MaxPositionError} > {tolerance}");
                Assert.Equal(0, match.MissingTriangles);
                Assert.Equal(0, match.FlippedTriangles);
                // The Draco variants were encoded from slightly different sources (some vertex counts differ), and vertices at
                // shared positions can match an ambiguous neighbour: allow 3% of outliers. Exactness is checked against the
                // reference decoder in DracoReferenceTests.
                Assert.True(match.NormalOutliers <= b.VertexCount * 3 / 100, $"{match.NormalOutliers} normal outliers");
                Assert.True(match.TexCoordOutliers <= b.VertexCount * 3 / 100, $"{match.TexCoordOutliers} texture coordinate outliers");
                Assert.True(match.MinNormalDot > .75f, $"normal dot {match.MinNormalDot}");
                Assert.True(match.MaxTexCoordError < 2 * uvTolerance, $"uv error {match.MaxTexCoordError}");
                Assert.True(match.MaxWeightError < .02f, $"weight error {match.MaxWeightError}");
                Assert.Equal(0, match.JointMismatches);
                Assert.Equal(a.Targets.Count, b.Targets.Count);
            }
        }
    }
}

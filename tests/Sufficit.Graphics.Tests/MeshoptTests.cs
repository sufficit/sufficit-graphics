using Sufficit.Graphics.Formats.Gltf;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>EXT_meshopt_compression decoded in C#: bitstream vectors from the specification and files written by gltfpack.</summary>
public class MeshoptTests(ITestOutputHelper output)
{
    private static string Fixtures()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Sufficit.Graphics.slnx")))
                return Path.Combine(dir.FullName, "tests", "Sufficit.Graphics.Tests", "fixtures", "meshopt");
        throw new InvalidOperationException("Repository root not found.");
    }

    [Fact]
    public void AttributeGroupFromTheSpecificationDecodes()
    {
        // Stride 4, 16 elements. Byte 0 uses the 4-bit sentinel group quoted in the specification; bytes 1 to 3 are all
        // zero deltas. The tail is 32 bytes and ends with the baseline element (zeros).
        byte[] stream = [0xa0, 0x02, 0x17, 0x5f, 0xf0, 0xbc, 0x77, 0xa9, 0x21, 0x00, 0x34, 0xb5, 0x00, 0x00, 0x00, .. new byte[32]];
        int[] deltas = [-1, -4, -3, 26, -91, 0, -6, 6, -4, -4, 5, -5, 1, -1, 0, 0];
        var decoded = new byte[64];
        MeshoptDecoder.DecodeAttributes(stream, 16, 4, decoded);
        var value = 0;
        for (var i = 0; i < 16; i++)
        {
            value += deltas[i];
            Assert.Equal((byte)value, decoded[i * 4]);
            Assert.Equal(0, decoded[i * 4 + 1] | decoded[i * 4 + 2] | decoded[i * 4 + 3]);
        }
    }

    [Fact]
    public void AttributeStreamsUseTheBaselineAndEveryGroupMode()
    {
        // Stride 4, 3 elements (one group, 13 ignored deltas). Byte 0: raw bytes (mode 3); byte 1: 2-bit codes with one
        // sentinel (mode 1); bytes 2 and 3: zeros (mode 0). Baseline element (10, 20, 30, 40).
        byte[] raw = [2, 4, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];                 // deltas +1, +2, -1
        byte[] twoBit = [0b01_11_00_00, 0, 0, 0, 200];                                // deltas 1 (zigzag: -1), sentinel 200 (+100), 0
        byte[] stream = [0xa0, 0x03, .. raw, 0x01, .. twoBit, 0x00, 0x00, .. new byte[28], 10, 20, 30, 40];
        var decoded = new byte[12];
        MeshoptDecoder.DecodeAttributes(stream, 3, 4, decoded);
        Assert.Equal([11, 19, 30, 40, 13, 119, 30, 40, 12, 119, 30, 40], decoded);
    }

    [Fact]
    public void TrianglesReuseEdgesAndReadExplicitIndices()
    {
        // 0xf0 with table entry 0x00: three new vertices (0, 1, 2). 0x00: most recent edge (0, 2) plus a new vertex (3).
        // 0xff with 0xff: three explicit indices as zigzag deltas from the last explicit one: 10, 7, 8.
        byte[] stream = [0xe1, 0xf0, 0x00, 0xff, 0xff, 20, 5, 2, .. new byte[16]];
        var decoded = new byte[18];
        MeshoptDecoder.DecodeTriangles(stream, 9, 2, decoded);
        Assert.Equal([0, 1, 2, 0, 2, 3, 10, 7, 8], System.Runtime.InteropServices.MemoryMarshal.Cast<byte, ushort>(decoded).ToArray());

        var wide = new byte[36];
        MeshoptDecoder.DecodeTriangles(stream, 9, 4, wide);
        Assert.Equal([0u, 1, 2, 0, 2, 3, 10, 7, 8], System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(wide).ToArray());
    }

    [Fact]
    public void IndexSequencesAlternateBetweenTwoBaselines()
    {
        // 5 and 6 on baseline 0 (deltas +5, +1), 100 on baseline 1 (delta +100, two varint bytes).
        byte[] stream = [0xd1, 20, 4, 0x91, 0x03, 0, 0, 0, 0];
        var decoded = new byte[12];
        MeshoptDecoder.DecodeIndexSequence(stream, 3, 4, decoded);
        Assert.Equal([5u, 6, 100], System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(decoded).ToArray());
    }

    [Fact]
    public void FiltersRebuildVectorsQuaternionsAndFloats()
    {
        // Octahedral, 8-bit: +Z, +X, and a vector in the lower hemisphere; the fourth component passes through.
        sbyte[] oct = [0, 0, 127, 5, 127, 0, 127, -7, 100, 100, 127, 0];
        var bytes = System.Runtime.InteropServices.MemoryMarshal.AsBytes(oct.AsSpan());
        MeshoptDecoder.FilterOctahedral(bytes, 3, 4);
        Assert.Equal([0, 0, 127, 5, 127, 0, 0, -7], oct[..8]);
        Assert.True(oct[10] < 0);
        Assert.InRange(MathF.Sqrt(oct[8] * oct[8] + oct[9] * oct[9] + oct[10] * oct[10]), 125, 129);

        // Quaternion: identity (w omitted, index 3), and a half turn around X stored with x omitted (index 0).
        short[] quat = [0, 0, 0, 32767, 0, 0, 0, 32764];
        MeshoptDecoder.FilterQuaternion(System.Runtime.InteropServices.MemoryMarshal.AsBytes(quat.AsSpan()), 2, 8);
        Assert.Equal([0, 0, 0, 32767, 32767, 0, 0, 0], quat);

        // Exponential: 2^-1 * 3 and 2^2 * -5.
        int[] exp = [unchecked((int)0xff000003), 0x02000000 | (-5 & 0xffffff)];
        var floats = System.Runtime.InteropServices.MemoryMarshal.AsBytes(exp.AsSpan());
        MeshoptDecoder.FilterExponential(floats, 2, 4);
        Assert.Equal([1.5f, -20f], System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(floats).ToArray());
    }

    [Fact]
    public void MalformedStreamsAreRejectedWithoutReadingOutOfBounds()
    {
        Assert.Throws<GltfException>(() => MeshoptDecoder.DecodeAttributes([0xa1, .. new byte[40]], 1, 4, new byte[4]));   // other version
        Assert.Throws<GltfException>(() => MeshoptDecoder.DecodeAttributes([0xa0, 0x03, 1, 2], 16, 4, new byte[64]));       // truncated
        Assert.Throws<GltfException>(() => MeshoptDecoder.DecodeAttributes([0xa0, .. new byte[40]], 4, 6, new byte[24]));   // stride
        Assert.Throws<GltfException>(() => MeshoptDecoder.DecodeAttributes([0xa0, 0x00, 0x00, 0x00, 0x00, .. new byte[32]], 16, 4, new byte[8]));
        Assert.Throws<GltfException>(() => MeshoptDecoder.DecodeTriangles([0xe1, 0xff, .. new byte[16]], 3, 2, new byte[6])); // missing data
        Assert.Throws<GltfException>(() => MeshoptDecoder.DecodeTriangles([0xe0, 0xf0, .. new byte[16]], 3, 2, new byte[6]));
        Assert.Throws<GltfException>(() => MeshoptDecoder.DecodeIndexSequence([0xd1, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0, 0, 0, 0], 1, 4, new byte[4]));
        Assert.Throws<GltfException>(() => MeshoptDecoder.DecodeIndexSequence([0xd1, 20, 0, 0, 0, 0], 1, 3, new byte[4]));
        // Random bytes never escape as anything but a GltfException.
        var random = new Random(7);
        for (var i = 0; i < 2000; i++)
        {
            var noise = new byte[random.Next(1, 200)];
            random.NextBytes(noise);
            noise[0] = (byte)(i % 3 == 0 ? 0xa0 : i % 3 == 1 ? 0xe1 : 0xd1);
            try
            {
                if (i % 3 == 0) MeshoptDecoder.DecodeAttributes(noise, 40, 8, new byte[320]);
                else if (i % 3 == 1) MeshoptDecoder.DecodeTriangles(noise, 30, 2, new byte[60]);
                else MeshoptDecoder.DecodeIndexSequence(noise, 30, 4, new byte[120]);
            }
            catch (GltfException) { }
        }
    }

    // Each triangle rotated so that it starts at its smallest index.
    private static uint[] Canonical(uint[] indices)
    {
        var result = (uint[])indices.Clone();
        for (var t = 0; t + 2 < result.Length; t += 3)
        {
            var (a, b, c) = (result[t], result[t + 1], result[t + 2]);
            (result[t], result[t + 1], result[t + 2]) = a <= b && a <= c ? (a, b, c) : b <= c ? (b, c, a) : (c, a, b);
        }
        return result;
    }

    private static Vector2 Uv(MeshPrimitive primitive, int vertex) => primitive.TexCoords.Count > 0 ? primitive.TexCoords[0][vertex] : default;

    // Every triangle as its three corners (position and UV), starting at the smallest corner; the list is sorted.
    private static List<string> Corners(MeshPrimitive primitive)
    {
        var result = new List<string>();
        var indices = primitive.Indices!;
        for (var t = 0; t + 2 < indices.Length; t += 3)
        {
            var corners = new[] { indices[t], indices[t + 1], indices[t + 2] }.Select(i => $"{primitive.Positions[i]:R}{Uv(primitive, (int)i):R}").ToArray();
            var first = Array.IndexOf(corners, corners.Min(StringComparer.Ordinal));
            result.Add(string.Join('|', corners[first], corners[(first + 1) % 3], corners[(first + 2) % 3]));
        }
        result.Sort(StringComparer.Ordinal);
        return result;
    }

    // Vertices that share a position and UV can still differ in their normal (hard edges): take the closest one.
    private static float NearestNormal(MeshPrimitive expected, MeshPrimitive actual, int vertex)
    {
        var best = float.MaxValue;
        for (var v = 0; v < expected.VertexCount; v++)
            if (expected.Positions[v] == actual.Positions[vertex] && Uv(expected, v) == Uv(actual, vertex))
                best = MathF.Min(best, Vector3.Distance(expected.Normals![v], actual.Normals![vertex]));
        return best;
    }

    public static TheoryData<string> Models()
    {
        var data = new TheoryData<string>();
        foreach (var directory in new[] { Fixtures(), Environment.GetEnvironmentVariable("SG_MESHOPT_DIR") })
            if (directory is not null && Directory.Exists(directory))
                foreach (var reference in Directory.GetFiles(directory, "*-ref.glb").Order()) data.Add(reference[..^"-ref.glb".Length]);
        return data;
    }

    [Theory]
    [MemberData(nameof(Models))]
    public void CompressedFilesMatchTheUncompressedReference(string model)
    {
        var reference = GltfReader.Load(model + "-ref.glb");
        foreach (var level in new[] { "-c", "-cc" })
        {
            var scene = GltfReader.Load(model + level + ".glb");
            var (expected, actual) = (reference.Meshes.SelectMany(m => m.Primitives).ToList(), scene.Meshes.SelectMany(m => m.Primitives).ToList());
            Assert.Equal(expected.Count, actual.Count);
            float position = 0, normal = 0, uv = 0, weight = 0, key = 0;
            for (var p = 0; p < expected.Count; p++)
            {
                var (e, a) = (expected[p], actual[p]);
                Assert.Equal(e.VertexCount, a.VertexCount);
                Assert.Equal(e.Indices!.Length, a.Indices!.Length);
                if (level == "-cc")
                {
                    // The higher level also reorders vertices and triangles: compare the geometry itself. Quantisation
                    // is the same, so the triangles (as corner positions and UVs) must be the same set, bit for bit.
                    Assert.Equal(Corners(e), Corners(a));
                    var normals = new Dictionary<(Vector3, Vector2), Vector3>();
                    for (var v = 0; v < e.VertexCount && e.Normals is not null; v++) normals[(e.Positions[v], Uv(e, v))] = e.Normals[v];
                    for (var v = 0; v < a.VertexCount && e.Normals is not null; v++)
                        if (normals.TryGetValue((a.Positions[v], Uv(a, v)), out var expectedNormal))
                            normal = MathF.Max(normal, MathF.Min(Vector3.Distance(expectedNormal, a.Normals![v]), NearestNormal(e, a, v)));
                    continue;
                }
                // Same vertex order: positions agree to float rounding. The triangle codec keeps the triangles and their
                // winding but may start each one at another corner.
                Assert.Equal(Canonical(e.Indices), Canonical(a.Indices));
                Assert.Equal(e.Joints, a.Joints);
                for (var v = 0; v < e.VertexCount; v++)
                {
                    position = MathF.Max(position, Vector3.Distance(e.Positions[v], a.Positions[v]));
                    if (e.Normals is not null) normal = MathF.Max(normal, Vector3.Distance(e.Normals[v], a.Normals![v]));
                    if (e.TexCoords.Count > 0) uv = MathF.Max(uv, Vector2.Distance(e.TexCoords[0][v], a.TexCoords[0][v]));
                    if (e.Weights is not null) weight = MathF.Max(weight, Vector4.Distance(e.Weights[v], a.Weights![v]));
                }
                Assert.Equal(e.Targets.Count, a.Targets.Count);
            }
            Assert.Equal(reference.Animations.Count, scene.Animations.Count);
            for (var c = 0; c < reference.Animations.Count; c++)
            {
                Assert.Equal(reference.Animations[c].Channels.Count, scene.Animations[c].Channels.Count);
                for (var ch = 0; ch < reference.Animations[c].Channels.Count; ch++)
                {
                    var (e, a) = (reference.Animations[c].Channels[ch].Sampler, scene.Animations[c].Channels[ch].Sampler);
                    var rotation = reference.Animations[c].Channels[ch].Path == Sufficit.Graphics.Animation.AnimationPath.Rotation;
                    Assert.Equal(e.Times, a.Times);
                    Assert.Equal(e.Values.Length, a.Values.Length);
                    var scale = MathF.Max(1, e.Values.Max(MathF.Abs));
                    for (var i = 0; i < e.Values.Length; i++)
                    {
                        // The quaternion filter stores q with its largest component positive: q and -q are the same rotation.
                        var sign = 1f;
                        if (rotation && e.Components == 4)
                        {
                            var k = i - i % 4;
                            sign = e.Values[k] * a.Values[k] + e.Values[k + 1] * a.Values[k + 1] + e.Values[k + 2] * a.Values[k + 2] + e.Values[k + 3] * a.Values[k + 3] < 0 ? -1 : 1;
                        }
                        key = MathF.Max(key, MathF.Abs(e.Values[i] - sign * a.Values[i]) / scale);
                    }
                }
            }
            output.WriteLine($"{Path.GetFileName(model)}{level}: {expected.Count} primitives, max error position {position:g3}, normal {normal:g3}, uv {uv:g3}, " +
                $"weight {weight:g3}, animation {key:g3} (relative)");
            Assert.InRange(position, 0, 1e-5f * MathF.Max(1, reference.ComputeBounds().Size.Length()));
            Assert.InRange(normal, 0, .05f);     // octahedral normals against 8-bit normals
            Assert.InRange(uv, 0, 1e-5f);
            Assert.InRange(weight, 0, 1e-5f);
            Assert.InRange(key, 0, 2e-3f);       // quaternion and exponential filters against 32-bit floats
        }
    }
}

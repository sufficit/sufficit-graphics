using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Sufficit.Graphics.Formats.Gltf.Draco;

namespace Sufficit.Graphics.Tests;

// The C# decoder must reproduce the reference Draco decoder bit for bit: tests/samples/draco-reference.txt holds the
// SHA-256 of every Khronos glTF-Draco primitive decoded by google/draco (see tests/samples/draco-reference.py).
[Trait(TestCategory.Name, TestCategory.Samples)]
public class DracoReferenceTests
{
    public static TheoryData<string> Models() => new(File.ReadLines(ReferencePath()).Select(l => l.Split(' ')[0]).Distinct());

    private static string ReferencePath() => RepositoryPaths.Samples("draco-reference.txt");

    [SkippableTheory]
    [MemberData(nameof(Models))]
    public void DecodedPrimitivesMatchTheReferenceDecoder(string model)
    {
        var gltf = SampleAssets.Require("khronos", model, "glTF-Draco", $"{model}.gltf");
        var expected = File.ReadLines(ReferencePath()).Select(l => l.Split(' ')).Where(p => p[0] == model)
            .ToDictionary(p => (int.Parse(p[1]), int.Parse(p[2])), p => p[3]);
        using var document = JsonDocument.Parse(File.ReadAllBytes(gltf));
        var root = document.RootElement;
        var buffers = new Dictionary<int, byte[]>();
        var checkedPrimitives = 0;
        var meshes = root.GetProperty("meshes");
        for (var m = 0; m < meshes.GetArrayLength(); m++)
        {
            var primitives = meshes[m].GetProperty("primitives");
            for (var p = 0; p < primitives.GetArrayLength(); p++)
            {
                if (!primitives[p].TryGetProperty("extensions", out var extensions) ||
                    !extensions.TryGetProperty("KHR_draco_mesh_compression", out var draco)) continue;
                var view = root.GetProperty("bufferViews")[draco.GetProperty("bufferView").GetInt32()];
                var bufferIndex = view.GetProperty("buffer").GetInt32();
                if (!buffers.TryGetValue(bufferIndex, out var buffer))
                    buffers[bufferIndex] = buffer = File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(gltf)!,
                        root.GetProperty("buffers")[bufferIndex].GetProperty("uri").GetString()!));
                var offset = view.TryGetProperty("byteOffset", out var o) ? o.GetInt32() : 0;
                var decoded = DracoDecoder.DecodeMesh(buffer.AsSpan(offset, view.GetProperty("byteLength").GetInt32()));

                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                hash.AppendData(MemoryMarshal.AsBytes(decoded.Indices.AsSpan()));
                foreach (var id in draco.GetProperty("attributes").EnumerateObject().Select(a => a.Value.GetInt32()).Distinct().Order())
                    hash.AppendData(MemoryMarshal.AsBytes(decoded.Attributes[id].Values.AsSpan()));
                Assert.Equal(expected[(m, p)], Convert.ToHexStringLower(hash.GetHashAndReset()));
                checkedPrimitives++;
            }
        }
        Assert.Equal(expected.Count, checkedPrimitives);
    }
}

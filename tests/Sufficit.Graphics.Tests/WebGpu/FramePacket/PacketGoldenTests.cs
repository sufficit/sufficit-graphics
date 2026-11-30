using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// Packet goldens: the SHA-256 of every frame of <see cref="PacketScenarios"/> is pinned in
/// <c>fixtures/packet-golden.txt</c>, so restructuring the frame builder (M13) must reproduce every packet byte for byte.
/// An intended change of the packet regenerates the file with <c>SUFFICIT_GRAPHICS_UPDATE_PACKET_GOLDEN=1</c>; commit it
/// with the change and say why in the message. The bytes hold transcendental results from the C runtime and fused
/// multiply-adds where the CPU has them, so the file records a fingerprint of the maths the recording machine computed
/// (<see cref="MathFingerprint"/>): the hashes are compared where the fingerprint matches, and elsewhere the test only
/// checks that two independent runs give the same bytes.
/// </summary>
public class PacketGoldenTests(ITestOutputHelper output)
{
    private const string FingerprintPrefix = "# maths ";

    /// <summary>
    /// SHA-256 of what this process computes for the functions the frame builder uses (single-precision trigonometry,
    /// powers and roots from the C runtime, and matrix products that may fuse multiply-adds), over many arguments.
    /// </summary>
    internal static string MathFingerprint()
    {
        var values = new List<float>();
        for (var i = 1; i <= 4096; i++)
        {
            var x = i * .0123f - 25;
            values.AddRange([MathF.Sin(x), MathF.Cos(x), MathF.Tan(x * .05f), MathF.Atan(x), MathF.Pow(MathF.Abs(x) + .5f, .37f), MathF.Sqrt(MathF.Abs(x))]);
            var m = Matrix4x4.CreateFromYawPitchRoll(x, x * .3f, x * .7f) * Matrix4x4.CreatePerspectiveFieldOfView(.8f, 1.5f, .01f, 100 + i);
            values.AddRange([m.M11, m.M23, m.M34, m.M43, Vector3.Transform(new Vector3(x, 1, -x), m).Z]);
        }
        return Convert.ToHexStringLower(SHA256.HashData(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(values))));
    }

    private static List<string> Lines()
    {
        var lines = new List<string>();
        foreach (var scenario in PacketScenarios.All)
        {
            var packets = PacketScenarios.Run(scenario);
            for (var i = 0; i < packets.Count; i++)
                lines.Add($"{scenario.Name}/{i} {packets[i].Length} {Convert.ToHexStringLower(SHA256.HashData(packets[i]))}");
        }
        return lines;
    }

    [Fact]
    public void EveryPacketMatchesItsGolden()
    {
        var path = RepositoryPaths.Fixtures("packet-golden.txt");
        var actual = Lines();
        Assert.Equal(actual, Lines()); // deterministic on every platform
        if (Environment.GetEnvironmentVariable("SUFFICIT_GRAPHICS_UPDATE_PACKET_GOLDEN") == "1")
        {
            var text = new StringBuilder("# Frame packet goldens: scenario/frame, bytes, SHA-256. See PacketGoldenTests.\n");
            text.Append(FingerprintPrefix).Append(MathFingerprint()).Append('\n');
            foreach (var line in actual) text.Append(line).Append('\n');
            File.WriteAllText(path, text.ToString());
            output.WriteLine($"Updated {path} ({actual.Count} frames).");
            return;
        }
        var file = File.ReadAllLines(path);
        var recorded = file.FirstOrDefault(line => line.StartsWith(FingerprintPrefix))?[FingerprintPrefix.Length..];
        if (recorded != MathFingerprint())
        {
            output.WriteLine($"The goldens were recorded where the maths differ ({recorded} vs {MathFingerprint()} here, {RuntimeInformation.RuntimeIdentifier}): only determinism was checked.");
            return;
        }
        var expected = file.Where(line => line.Length > 0 && !line.StartsWith('#')).ToList();
        var differences = new List<string>();
        for (var i = 0; i < Math.Max(expected.Count, actual.Count); i++)
        {
            var (e, a) = (i < expected.Count ? expected[i] : "(none)", i < actual.Count ? actual[i] : "(none)");
            if (e != a) differences.Add($"expected {e}\n  actual {a}");
        }
        foreach (var difference in differences.Take(20)) output.WriteLine(difference);
        Assert.True(differences.Count == 0, $"{differences.Count} of {actual.Count} frames differ from {path}:\n{string.Join("\n", differences.Take(5))}");
        output.WriteLine($"{actual.Count} frames in {PacketScenarios.All.Count} scenarios match.");
    }
}

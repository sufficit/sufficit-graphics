using System.Text.RegularExpressions;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

/// <summary>KTX2 textures: the format table owned by C# and the pinning of the third-party transcoder.</summary>
public class CompressedTextureTests
{
    private static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Sufficit.Graphics.slnx"))) return dir.FullName;
        throw new InvalidOperationException("Repository root not found.");
    }

    [Fact]
    public void PreferredFormatsCoverDesktopAndMobileWithAlpha()
    {
        var formats = CompressedTextureFormat.Preferred;
        Assert.Equal(["texture-compression-bc", "texture-compression-astc", "texture-compression-etc2"], formats.Select(f => f.Feature));
        Assert.Equal(["bc7-rgba-unorm", "astc-4x4-unorm", "etc2-rgba8unorm"], formats.Select(f => f.Format));
        // Basis transcoder targets: cTFBC7_RGBA = 6, cTFASTC_4x4_RGBA = 10, cTFETC2_RGBA = 1; all use 16-byte 4x4 blocks.
        Assert.Equal([6, 10, 1], formats.Select(f => f.Basis));
        Assert.All(formats, f => Assert.Equal(16, f.BlockBytes));
        // The executor appends "-srgb" for colour textures, so the names must not carry it.
        Assert.All(formats, f => Assert.DoesNotContain("srgb", f.Format));
    }

    [Fact]
    public void TheTranscoderIsPinnedByCommitAndHashAndNotCommitted()
    {
        var root = Root();
        var project = File.ReadAllText(Path.Combine(root, "src", "Sufficit.Graphics.WebGpu", "Sufficit.Graphics.WebGpu.csproj"));
        var commit = Regex.Match(project, "<BasisCommit>([0-9a-f]{40})</BasisCommit>");
        Assert.True(commit.Success, "The Basis transcoder must be pinned to a full commit hash.");
        Assert.Equal(2, Regex.Matches(project, "Sha256=\"[0-9a-f]{64}\"").Count);
        Assert.Contains("VerifyFileHash", project);
        // The notice shipped in the package names the same commit, and the binaries stay out of the repository.
        Assert.Contains(commit.Groups[1].Value, File.ReadAllText(Path.Combine(root, "THIRD-PARTY-NOTICES.md")));
        Assert.Contains("src/Sufficit.Graphics.WebGpu/wwwroot/basis/", File.ReadAllText(Path.Combine(root, ".gitignore")));
    }
}

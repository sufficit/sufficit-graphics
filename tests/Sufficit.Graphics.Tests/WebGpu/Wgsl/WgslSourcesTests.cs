using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

// C18 T11: the WGSL modules by name, exported to files and read back for hot reload.
public class WgslSourcesTests
{
    [Fact]
    public void EveryModuleHasItsBuiltInSource()
    {
        Assert.Equal(["scene", "mipmap", "output", "equirect", "prefilter", "water", "rain", "bloom", "occlusion", "cull"], WgslSources.Names);
        Assert.Equal(WgslShaders.Scene, WgslSources.Get("scene"));
        Assert.Equal(WgslShaders.Output(true), WgslSources.Get("output", 4));
        Assert.Equal(WgslShaders.Output(false), WgslSources.Get("output", 1));
        Assert.Equal(WgslShaders.Water(false), WgslSources.Get("water", 1));
        Assert.All(WgslSources.Names, name => Assert.Contains("fn ", WgslSources.Get(name), StringComparison.Ordinal));
        Assert.Throws<ArgumentException>(() => WgslSources.Get("sky"));
    }

    [Fact]
    public void ExportedFilesReadBackAndOverrideOnlyWhatTheyName()
    {
        var directory = Path.Combine(Path.GetTempPath(), "sg-wgsl-" + Guid.NewGuid().ToString("N"));
        try
        {
            Assert.Equal(10, WgslSources.Export(directory, sampleCount: 1).Count);
            File.WriteAllText(Path.Combine(directory, "output.wgsl"), "// edited");
            // A second export keeps the edits unless asked to overwrite.
            Assert.Empty(WgslSources.Export(directory, sampleCount: 1));
            File.Delete(Path.Combine(directory, "rain.wgsl"));
            File.WriteAllText(Path.Combine(directory, "notes.txt"), "ignored");
            var read = WgslSources.Read(directory);
            Assert.Equal(9, read.Count);
            Assert.Equal("// edited", read["output"]);
            var resolved = WgslSources.Resolve(new Dictionary<string, string> { ["output"] = "// edited" }, 1);
            Assert.Equal(10, resolved.Count);
            Assert.Equal("// edited", resolved["output"]);
            Assert.Equal(WgslShaders.Rain, resolved["rain"]);
            Assert.Throws<ArgumentException>(() => WgslSources.Resolve(new Dictionary<string, string> { ["sky"] = "" }, 1));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }
}

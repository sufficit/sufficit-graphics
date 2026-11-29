using Sufficit.Graphics.Formats.Blender;
using Sufficit.Graphics.Formats.Gltf;

namespace Sufficit.Graphics.Tests;

// Parts of the FBX/USD converter that need no Blender: discovery, arguments, the embedded script, and the process
// handling through a stand-in executable that behaves like Blender.
public class BlenderConverterTests
{
    [Theory]
    [InlineData("a.fbx", true)]
    [InlineData("a.FBX", true)]
    [InlineData("a.usd", true)]
    [InlineData("a.usda", true)]
    [InlineData("a.usdc", true)]
    [InlineData("a.usdz", true)]
    [InlineData("a.glb", false)]
    [InlineData("a.obj", false)]
    public void SupportsFbxAndUsdOnly(string path, bool supported) => Assert.Equal(supported, BlenderConverter.Supports(path));

    [Fact]
    public void ArgumentsRunTheScriptInBackgroundWithFactorySettings()
    {
        var arguments = BlenderConverter.BuildArguments("s.py", "in.fbx", "out.glb");
        Assert.Equal(["--background", "--factory-startup", "--python-exit-code", "3", "--python", "s.py", "--", "in.fbx", "out.glb"], arguments);
        Assert.Equal("--no-animations", BlenderConverter.BuildArguments("s.py", "in.fbx", "out.glb", new BlenderConversionOptions { Animations = false })[^1]);
    }

    [Fact]
    public void EmbeddedScriptImportsBothFormatsAndExportsGlb()
    {
        var script = BlenderConverter.Script();
        Assert.StartsWith("# Purpose:", script);
        Assert.Contains("# Usage:", script);
        Assert.Contains("# Last modified:", script);
        Assert.Contains("bpy.ops.import_scene.fbx", script);
        Assert.Contains("bpy.ops.wm.usd_import", script);
        Assert.Contains("export_format\": \"GLB\"", script);
    }

    [Fact]
    public void LocatesBlenderThroughTheVariableThenThePath()
    {
        var directory = Directory.CreateTempSubdirectory("sufficit-blender-");
        try
        {
            var executable = Path.Combine(directory.FullName, OperatingSystem.IsWindows() ? "blender.exe" : "blender");
            File.WriteAllText(executable, "");
            Assert.Equal(executable, BlenderConverter.Locate(executable, null));
            Assert.Null(BlenderConverter.Locate(Path.Combine(directory.FullName, "missing"), directory.FullName));
            Assert.Equal(executable, BlenderConverter.Locate(null, string.Join(Path.PathSeparator, "/nonexistent", directory.FullName)));
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public void MissingExecutableGivesAClearError()
    {
        var converter = new BlenderConverter(Path.Combine(Path.GetTempPath(), "no-such-blender-" + Guid.NewGuid().ToString("N")));
        var input = Path.Combine(Path.GetTempPath(), $"sufficit-{Guid.NewGuid():N}.fbx");
        File.WriteAllText(input, "");
        try
        {
            var error = Assert.Throws<BlenderConversionException>(() => converter.Convert(input, input + ".glb"));
            Assert.Contains("could not be started", error.Message);
            Assert.Throws<BlenderConversionException>(() => converter.Convert(Path.ChangeExtension(input, ".obj"), "x.glb"));
        }
        finally
        {
            File.Delete(input);
        }
    }

    [SkippableFact]
    public void RunsAStandInBlenderAndReadsItsGlb()
    {
        Skip.If(OperatingSystem.IsWindows(), "The stand-in executable is a shell script.");
        var directory = Directory.CreateTempSubdirectory("sufficit-blender-");
        try
        {
            var glb = Path.Combine(directory.FullName, "fixture.glb");
            GltfWriter.Save(GltfTests.SampleScene(), glb);
            var input = Path.Combine(directory.FullName, "model.usdz");
            File.WriteAllText(input, "");
            // Writes the fixture to the output argument (the one after "--" and the input), like convert.py does.
            var good = StandIn(directory.FullName, "good", $$"""
                while [ "$1" != "--" ]; do shift; done
                cp '{{glb}}' "$3"
                echo 'SUFFICIT_RESULT {"meshes": 1}'
                """);
            var result = new BlenderConverter(good).Convert(input, Path.Combine(directory.FullName, "out", "model.glb"));
            Assert.Equal("{\"meshes\": 1}", result.Summary);
            Assert.True(File.Exists(result.Output));
            var scene = new BlenderConverter(good).Load(input);
            Assert.Equal(GltfTests.SampleScene().CountTriangles(), scene.CountTriangles());

            var bad = StandIn(directory.FullName, "bad", "echo 'SUFFICIT_ERROR the input has no meshes'\nexit 5");
            var error = Assert.Throws<BlenderConversionException>(() => new BlenderConverter(bad).Convert(input, Path.Combine(directory.FullName, "bad.glb")));
            Assert.Equal(5, error.ExitCode);
            Assert.Contains("the input has no meshes", error.Message);

            var slow = StandIn(directory.FullName, "slow", "sleep 30");
            var timeout = Assert.Throws<BlenderConversionException>(() => new BlenderConverter(slow)
                .Convert(input, Path.Combine(directory.FullName, "slow.glb"), new BlenderConversionOptions { Timeout = TimeSpan.FromMilliseconds(300) }));
            Assert.Contains("did not finish", timeout.Message);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    private static string StandIn(string directory, string name, string body)
    {
        if (OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var path = Path.Combine(directory, name);
        File.WriteAllText(path, "#!/bin/sh\n" + body + "\n");
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return path;
    }
}

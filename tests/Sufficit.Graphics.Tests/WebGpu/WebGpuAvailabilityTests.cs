using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

/// <summary>There is no fallback renderer: when WebGPU is missing the user gets a reason and something to do.</summary>
public class WebGpuAvailabilityTests
{
    private const string LinuxChrome = "Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/158.0.0.0 Safari/537.36";
    private const string Firefox = "Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:140.0) Gecko/20100101 Firefox/140.0";

    [Fact]
    public void AnAdapterMeansAvailable()
    {
        var result = WebGpuAvailability.From(true, true, true, "Linux", LinuxChrome);
        Assert.True(result.Available);
        Assert.Equal(WebGpuUnavailableReason.None, result.Reason);
    }

    [Fact]
    public void EachCauseGetsItsOwnReasonAndHint()
    {
        var insecure = WebGpuAvailability.From(false, false, false, "Windows", Firefox);
        Assert.Equal(WebGpuUnavailableReason.InsecureContext, insecure.Reason);
        Assert.Contains("HTTPS", insecure.Hint);

        var old = WebGpuAvailability.From(false, true, false, "Windows", Firefox);
        Assert.Equal(WebGpuUnavailableReason.NotSupported, old.Reason);
        Assert.Contains("Firefox 141", old.Hint);

        var linux = WebGpuAvailability.From(true, true, false, "Linux", LinuxChrome);
        Assert.Equal(WebGpuUnavailableReason.NoAdapter, linux.Reason);
        Assert.Contains("chrome://flags/#enable-unsafe-webgpu", linux.Hint);

        // Android reports Linux too, but the desktop flags do not apply there.
        var android = WebGpuAvailability.From(true, true, false, "Linux", LinuxChrome.Replace("X11; Linux x86_64", "Linux; Android 16"));
        Assert.DoesNotContain("chrome://flags", android.Hint);
        Assert.Contains("chrome://gpu", android.Hint);

        var other = WebGpuAvailability.From(true, true, false, "Windows", Firefox, "blocked");
        Assert.Contains("hardware acceleration", other.Hint);
        Assert.DoesNotContain("chrome://", other.Hint);
        Assert.Equal("blocked", other.Detail);

        var failed = WebGpuAvailability.StartFailed("device lost");
        Assert.False(failed.Available);
        Assert.Equal(WebGpuUnavailableReason.Failed, failed.Reason);
        foreach (var result in new[] { insecure, old, linux, android, other, failed })
        {
            Assert.False(result.Available);
            Assert.NotEmpty(result.Message);
            Assert.NotEmpty(result.Hint);
        }
    }
}

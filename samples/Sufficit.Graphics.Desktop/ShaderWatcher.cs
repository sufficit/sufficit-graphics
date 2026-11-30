using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Desktop;

/// <summary>
/// Development helper for <c>--shaders &lt;dir&gt;</c>: exports the built-in WGSL modules into the directory (keeping files
/// already there), watches its <c>*.wgsl</c> files and, after a save settles, hands the render loop the new sources for
/// <c>NativeRenderer.ReloadShaders</c>. The watcher only raises a flag; the reload happens on the render thread.
/// </summary>
internal sealed class ShaderWatcher : IDisposable
{
    private readonly FileSystemWatcher _watcher;
    private readonly string _directory;
    private long _changedAt = long.MaxValue;

    internal ShaderWatcher(string directory, int sampleCount)
    {
        _directory = Path.GetFullPath(directory);
        var written = WgslSources.Export(_directory, sampleCount);
        Console.WriteLine($"shaders: {_directory} ({written.Count} written, edit and save to reload)");
        _watcher = new FileSystemWatcher(_directory, "*" + WgslSources.FileExtension) { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName };
        _watcher.Changed += Touched;
        _watcher.Created += Touched;
        _watcher.Renamed += Touched;
        _watcher.EnableRaisingEvents = true;
    }

    /// <summary>The sources to reload once the files have been quiet for a moment (editors write in several steps), else null.</summary>
    internal IReadOnlyDictionary<string, string>? TakeChanges()
    {
        var changed = Interlocked.Read(ref _changedAt);
        if (changed == long.MaxValue || Environment.TickCount64 - changed < 200) return null;
        Interlocked.Exchange(ref _changedAt, long.MaxValue);
        try { return WgslSources.Read(_directory); }
        catch (IOException) { Interlocked.Exchange(ref _changedAt, Environment.TickCount64); return null; }
    }

    /// <summary>The sources in the directory now (the first load).</summary>
    internal IReadOnlyDictionary<string, string> Current => WgslSources.Read(_directory);

    private void Touched(object sender, FileSystemEventArgs e) => Interlocked.Exchange(ref _changedAt, Environment.TickCount64);

    public void Dispose() => _watcher.Dispose();
}

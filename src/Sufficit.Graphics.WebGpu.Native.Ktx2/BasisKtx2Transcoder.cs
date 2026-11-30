using Wasmtime;

namespace Sufficit.Graphics.WebGpu.Native.Ktx2;

/// <summary>
/// <see cref="IKtx2Transcoder"/> over the upstream Basis Universal transcoder (the WASI build of the pinned release, run
/// in Wasmtime). It reads ETC1S (BasisLZ) and UASTC files, Zstandard-supercompressed or not, and gives BC7, ASTC 4x4,
/// ETC2 or RGBA8, the same code and targets the browser executor uses. Instances are thread-safe; calls are serialised.
/// </summary>
public sealed partial class BasisKtx2Transcoder : IKtx2Transcoder, IDisposable
{
    private const int Rgba32 = 13; // basist::transcoder_texture_format::cTFRGBA32
    private readonly Lock _gate = new();
    private readonly Store _store;
    private readonly Instance _instance;
    private readonly Memory _memory;
    private readonly Func<long, long> _alloc;
    private readonly Action<long> _free;
    private bool _disposed;

    /// <summary>Instantiates the transcoder (the module is compiled once per process, in about 50 ms).</summary>
    public BasisKtx2Transcoder()
    {
        var (engine, module) = Shared.Value;
        _store = new Store(engine);
        _store.SetWasiConfiguration(new WasiConfiguration());
        using var linker = new Linker(engine);
        linker.DefineWasi();
        _instance = linker.Instantiate(_store, module);
        _memory = _instance.GetMemory("memory") ?? throw new InvalidOperationException("The Basis transcoder exports no memory.");
        _alloc = _instance.GetFunction<long, long>("bt_alloc") ?? throw Missing("bt_alloc");
        _free = _instance.GetAction<long>("bt_free") ?? throw Missing("bt_free");
        (_instance.GetAction("bt_init") ?? throw Missing("bt_init"))();
    }

    /// <summary>Basis Universal release of the embedded transcoder.</summary>
    public static string Version => "v2_50";

    /// <inheritdoc />
    public Ktx2Image Transcode(ReadOnlySpan<byte> data, ReadOnlySpan<int> targets)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var file = Copy(data);
            long handle = 0;
            try
            {
                handle = Call<long, int, long>("bt_ktx2_open")(file, data.Length);
                if (handle == 0) throw new InvalidDataException("Not a valid KTX2 file.");
                var (width, height, levels) = (Query("bt_ktx2_get_width", handle), Query("bt_ktx2_get_height", handle),
                    Math.Max(1, Query("bt_ktx2_get_levels", handle)));
                if (Query("bt_ktx2_start_transcoding", handle) == 0) throw new InvalidDataException("The Basis transcoder could not start.");
                // Block formats need a base level in whole 4x4 blocks; anything else becomes RGBA8 (as in the browser).
                var target = width % 4 == 0 && height % 4 == 0 && targets.Length > 0 ? 0 : -1;
                var basis = target >= 0 ? targets[target] : Rgba32;
                var images = new byte[levels][];
                for (var level = 0; level < levels; level++) images[level] = TranscodeLevel(handle, level, basis);
                return new Ktx2Image(width, height, target, images);
            }
            finally
            {
                if (handle != 0) Call<long>("bt_ktx2_close")(handle);
                _free(file);
            }
        }
    }

    private byte[] TranscodeLevel(long handle, int level, int basis)
    {
        var width = Call<long, int, int, int, int>("bt_ktx2_get_level_orig_width")(handle, level, 0, 0);
        var height = Call<long, int, int, int, int>("bt_ktx2_get_level_orig_height")(handle, level, 0, 0);
        var bytes = Call<int, int, int, int>("bt_basis_compute_transcoded_image_size_in_bytes")(basis, width, height);
        var unit = Call<int, int>("bt_basis_get_bytes_per_block_or_pixel")(basis);
        var output = _alloc(bytes);
        try
        {
            var transcode = _instance.GetFunction("bt_ktx2_transcode_image_level") ?? throw Missing("bt_ktx2_transcode_image_level");
            // (file, level, layer, face, output, size in blocks or pixels, format, flags, row pitch, rows, channel 0, channel 1, state)
            var ok = transcode.Invoke(handle, level, 0, 0, output, bytes / unit, basis, 0, 0, 0, -1, -1, 0L);
            if (ok is not int done || done == 0) throw new InvalidDataException($"Level {level} could not be transcoded.");
            return _memory.GetSpan(output, bytes).ToArray();
        }
        finally { _free(output); }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _store.Dispose();
        }
    }
}

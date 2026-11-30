using Wasmtime;
using Module = Wasmtime.Module;

namespace Sufficit.Graphics.WebGpu.Native.Ktx2;

public sealed partial class BasisKtx2Transcoder
{
    // The transcoder is a 64-bit WASI module (memory64): pointers and handles are i64, sizes and indices i32.
    private static readonly Lazy<(Engine Engine, Module Module)> Shared = new(() =>
    {
        using var stream = typeof(BasisKtx2Transcoder).Assembly.GetManifestResourceStream("basisu_transcoder_module_st.wasm")
            ?? throw new InvalidOperationException("The Basis transcoder is not embedded in this build.");
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        var engine = new Engine();
        return (engine, Module.FromBytes(engine, "basisu_transcoder", bytes.ToArray()));
    });

    private long Copy(ReadOnlySpan<byte> data)
    {
        var pointer = _alloc(data.Length);
        if (pointer == 0) throw new OutOfMemoryException("The Basis transcoder could not allocate the file.");
        data.CopyTo(_memory.GetSpan(pointer, data.Length));
        return pointer;
    }

    private int Query(string name, long handle) => Call<long, int>(name)(handle);

    private Func<TA, TResult?> Call<TA, TResult>(string name) => _instance.GetFunction<TA, TResult>(name) ?? throw Missing(name);

    private Func<TA, TB, TResult?> Call<TA, TB, TResult>(string name) => _instance.GetFunction<TA, TB, TResult>(name) ?? throw Missing(name);

    private Func<TA, TB, TC, TResult?> Call<TA, TB, TC, TResult>(string name) => _instance.GetFunction<TA, TB, TC, TResult>(name) ?? throw Missing(name);

    private Func<TA, TB, TC, TD, TResult?> Call<TA, TB, TC, TD, TResult>(string name) =>
        _instance.GetFunction<TA, TB, TC, TD, TResult>(name) ?? throw Missing(name);

    private Action<TA> Call<TA>(string name) => _instance.GetAction<TA>(name) ?? throw Missing(name);

    private static MissingMethodException Missing(string name) => new($"The Basis transcoder does not export {name}.");
}

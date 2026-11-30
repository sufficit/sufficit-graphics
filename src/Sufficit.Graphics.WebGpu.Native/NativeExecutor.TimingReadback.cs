using WebGpuSharp;
using Buffer = WebGpuSharp.Buffer;

namespace Sufficit.Graphics.WebGpu.Native;

internal sealed partial class NativeExecutor
{
    // One buffer of the timestamp ring: the kinds of the passes it timed, and its map callback (created once, so a timed
    // frame allocates nothing). Maps complete on WebGPUSharp's event thread.
    private sealed class TimingReadback
    {
        internal TimingReadback(NativeExecutor owner, Buffer buffer, Action<MapAsyncStatus, ReadOnlySpan<byte>> callback) =>
            (Owner, Buffer, Callback) = (owner, buffer, callback);

        internal NativeExecutor Owner { get; }
        internal Buffer Buffer { get; }
        internal Action<MapAsyncStatus, ReadOnlySpan<byte>> Callback { get; }
        internal int[] Kinds { get; } = new int[GpuTimings.QueryCapacity / 2];
        internal int Count { get; set; }
        internal volatile bool Busy;
    }
}

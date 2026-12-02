using WebGpuSharp;
using Buffer = WebGpuSharp.Buffer;

namespace Sufficit.Graphics.WebGpu.Native;

// Port of the timing part of sufficit-graphics-webgpu.js (initTiming, beginPass, resolveTiming, readTiming): C# owns the
// pass table and asks for timing per frame (header word 38); every render pass of a timed frame writes a begin and an end
// timestamp, resolved into a free buffer of a small ring that is mapped without waiting.
internal sealed partial class NativeExecutor
{
    private QuerySet? _querySet;
    private Buffer? _resolveBuffer;
    private TimingReadback[] _readbacks = [];
    private TimingReadback? _timing;
    private readonly object _timingGate = new();
    private bool _timingDisposed;
    private readonly double[] _lastTiming = new double[GpuTimings.QueryCapacity];
    private int _lastTimingLength;

    /// <summary>The device has timestamp queries (the renderer asked for them and the adapter had them).</summary>
    internal bool TimingSupported => _querySet is not null;

    private void InitTiming()
    {
        if (!_device.HasFeature(FeatureName.TimestampQuery)) return;
        var querySet = new QuerySetDescriptor { Type = QueryType.Timestamp, Count = GpuTimings.QueryCapacity, Label = "pass timestamps" };
        _querySet = _device.CreateQuerySet(in querySet);
        _resolveBuffer = CreateBuffer(GpuTimings.QueryCapacity * 8, BufferUsage.QueryResolve | BufferUsage.CopySrc);
        _readbacks = new TimingReadback[GpuTimings.Ring];
        for (var i = 0; i < _readbacks.Length; i++)
        {
            TimingReadback? readback = null;
            readback = new TimingReadback(this, CreateBuffer(GpuTimings.QueryCapacity * 8, BufferUsage.MapRead | BufferUsage.CopyDst),
                (status, _) => Read(readback!, status));
            _readbacks[i] = readback;
        }
    }

    /// <summary>Label passes by kind and group them in debug groups (NativeRendererOptions.Labels).</summary>
    internal bool Labels { get; set; }

    // The kind of the open pass debug group, or -1.
    private int _group = -1;

    // Begins a render pass of the given kind: timestamps when this frame is timed (until the query set is full) and, with
    // labels on, the kind's label (decided in C#) on the pass and one debug group per run of passes of the same kind.
    private RenderPassEncoder BeginPass(CommandEncoder encoder, RenderPassKind kind, RenderPassDescriptor descriptor)
    {
        if (Labels)
        {
            var label = GpuTimings.PassLabels[(int)kind];
            descriptor.Label = label;
            if (_group != (int)kind)
            {
                EndGroup(encoder);
                encoder.PushDebugGroup(label);
                _group = (int)kind;
            }
        }
        if (_timing is { } timing && timing.Count * 2 < GpuTimings.QueryCapacity)
        {
            var i = (uint)timing.Count * 2;
            timing.Kinds[timing.Count++] = (int)kind;
            descriptor.TimestampWrites = new PassTimestampWrites { QuerySet = _querySet!, BeginningOfPassWriteIndex = i, EndOfPassWriteIndex = i + 1 };
        }
        return encoder.BeginRenderPass(in descriptor);
    }

    // A compute pass of the given kind (the GPU culling pass), timed and labelled as BeginPass does.
    private ComputePassEncoder BeginCompute(CommandEncoder encoder, RenderPassKind kind)
    {
        var descriptor = new ComputePassDescriptor();
        if (Labels)
        {
            var label = GpuTimings.PassLabels[(int)kind];
            descriptor.Label = label;
            if (_group != (int)kind)
            {
                EndGroup(encoder);
                encoder.PushDebugGroup(label);
                _group = (int)kind;
            }
        }
        if (_timing is { } timing && timing.Count * 2 < GpuTimings.QueryCapacity)
        {
            var i = (uint)timing.Count * 2;
            timing.Kinds[timing.Count++] = (int)kind;
            descriptor.TimestampWrites = new PassTimestampWrites { QuerySet = _querySet!, BeginningOfPassWriteIndex = i, EndOfPassWriteIndex = i + 1 };
        }
        return encoder.BeginComputePass(in descriptor);
    }

    // Closes the open pass debug group (before the frame's encoder finishes).
    private void EndGroup(CommandEncoder encoder)
    {
        if (_group < 0) return;
        encoder.PopDebugGroup();
        _group = -1;
    }

    // Picks a free readback buffer when the packet asks for timing (none free: this frame is not timed).
    private void StartTiming(bool requested)
    {
        (_timing, _group) = (null, -1);
        if (!requested) return;
        foreach (var readback in _readbacks)
            if (!readback.Busy) { (_timing = readback).Count = 0; return; }
    }

    // After the frame's passes: resolve its timestamps into the chosen readback buffer.
    private void ResolveTiming(CommandEncoder encoder)
    {
        if (_timing is not { Count: > 0 } timing) return;
        var n = (uint)timing.Count * 2;
        encoder.ResolveQuerySet(_querySet!, 0, n, _resolveBuffer!, 0);
        encoder.CopyBufferToBuffer(_resolveBuffer!, 0, timing.Buffer, 0, n * 8);
    }

    // After submit: map without waiting; the callback keeps the frame as raw (kind, nanoseconds) pairs.
    private void ReadTiming()
    {
        var timing = _timing;
        _timing = null;
        if (timing is not { Count: > 0 }) return;
        timing.Busy = true;
        try { timing.Buffer.Map(MapMode.Read, 0, (nuint)(timing.Count * 16), timing.Callback); }
        catch
        {
            timing.Busy = false;
            throw;
        }
    }

    // WebGPUSharp completes maps on its own event thread. The binding releases its map state-change lock just before
    // entering this callback. Dispose leaves busy buffers to the callback instead of waiting for a map notification.
    private void Read(TimingReadback timing, MapAsyncStatus status)
    {
        lock (_timingGate)
        {
            try
            {
                if (_timingDisposed) { timing.Buffer.Destroy(); return; }
                if (status != MapAsyncStatus.Success) return;
                // The range is counted in 64-bit ticks. Unmap only after the binding has released the range's read lock.
                try
                {
                    timing.Buffer.GetConstMappedRange<ulong, TimingReadback>(0, (nuint)(timing.Count * 2),
                        static (ticks, t) => t.Owner.Store(t, ticks), timing);
                }
                finally { timing.Buffer.Unmap(); }
            }
            finally { timing.Busy = false; }
        }
    }

    private void Store(TimingReadback timing, ReadOnlySpan<ulong> ticks)
    {
        for (var i = 0; i < timing.Count; i++)
        {
            _lastTiming[i * 2] = timing.Kinds[i];
            _lastTiming[i * 2 + 1] = ticks[i * 2 + 1] > ticks[i * 2] ? ticks[i * 2 + 1] - ticks[i * 2] : 0;
        }
        _lastTimingLength = timing.Count * 2;
    }

    private void ReleaseTimingReadbacks()
    {
        lock (_timingGate)
        {
            _timingDisposed = true;
            foreach (var timing in _readbacks)
                if (!timing.Busy) timing.Buffer.Destroy();
        }
    }

    /// <summary>Copies the last frame read back as (kind, nanoseconds) pairs into <paramref name="destination"/>; returns the length.</summary>
    internal int CopyTimings(Span<double> destination)
    {
        lock (_timingGate)
        {
            _lastTiming.AsSpan(0, _lastTimingLength).CopyTo(destination);
            return _lastTimingLength;
        }
    }
}

using WebGpuSharp;
using Buffer = WebGpuSharp.Buffer;

namespace Sufficit.Graphics.WebGpu.Native;

// Port of sufficit-graphics-webgpu-culling.js: GPU culling of large instance sets (C29). C# decides the sets, their
// regions and argument records and owns the WGSL ("cull"); this only sizes the buffers, writes the packet's sections and
// runs the compute pass, one dispatch per set.
internal sealed partial class NativeExecutor
{
    private const ulong CullSetBytes = 128, UniformStep = 256, ArgsBytes = 20, RecordBytes = 48;
    private const uint Workgroup = 64;

    private Buffer _cullSetBuffer = null!, _recordBuffer = null!, _argsBuffer = null!;
    private Buffer? _cullUniform;
    private int _cullCapacity, _recordCapacity;
    private uint[] _cullCounts = [];
    private ComputePipeline? _cullPipeline;
    private BindGroupLayout? _cullLayout;
    private BindGroup? _cullGroup;
    private Buffer?[] _cullGroupKey = [];

    // Bound by the scene group (bindings 17 and 18) whether or not the scene has sets.
    private void InitCulling()
    {
        _cullSetBuffer = CreateBuffer(CullSetBytes, BufferUsage.Storage | BufferUsage.CopyDst);
        _recordBuffer = CreateBuffer(RecordBytes, BufferUsage.Storage | BufferUsage.CopyDst);
        _argsBuffer = CreateBuffer(ArgsBytes, BufferUsage.Indirect | BufferUsage.Storage | BufferUsage.CopyDst);
    }

    private static ulong Pow2(ulong n) => Math.Max(256, 1UL << (int)Math.Ceiling(Math.Log2(Math.Max(1, n))));

    // Sizes the buffers from header words 46 to 50. Returns true when a buffer of the scene bind group was replaced. The
    // record buffer holds what C# uploaded over many frames: a new one is empty, so the executor asks C# for everything again.
    private bool CullBuffers(int sets, int args, int records)
    {
        var grew = false;
        if (_cullSetBuffer.GetSize() < (ulong)sets * CullSetBytes)
        {
            _cullSetBuffer.Destroy();
            _cullSetBuffer = CreateBuffer(Pow2((ulong)sets * CullSetBytes), BufferUsage.Storage | BufferUsage.CopyDst);
            grew = true;
        }
        if ((ulong)records * RecordBytes > _recordBuffer.GetSize() || (records == 0 && _recordCapacity > 0))
        {
            if (_recordCapacity > 0 && records > 0) _needFull = true;
            _recordBuffer.Destroy();
            _recordBuffer = CreateBuffer(Math.Max(RecordBytes, (ulong)records * RecordBytes), BufferUsage.Storage | BufferUsage.CopyDst);
            grew = true;
        }
        _recordCapacity = records;
        if (_argsBuffer.GetSize() < (ulong)args * ArgsBytes)
        {
            _argsBuffer.Destroy();
            _argsBuffer = CreateBuffer(Pow2((ulong)args * ArgsBytes), BufferUsage.Indirect | BufferUsage.Storage | BufferUsage.CopyDst);
        }
        if (_cullCapacity < sets)
        {
            _cullUniform?.Destroy();
            _cullCapacity = Math.Max(sets, _cullCapacity * 2);
            _cullUniform = CreateBuffer((ulong)_cullCapacity * UniformStep, BufferUsage.Uniform | BufferUsage.CopyDst);
        }
        return grew;
    }

    // The sections after the pass graph: set entries (storage for the vertex stage, and one uniform slot per set for the
    // compute pass), argument records (instance counts 0, so the pass counts from scratch) and record upload runs.
    private void WriteCulling(ReadOnlySpan<byte> packet, ReadOnlySpan<uint> words, PacketLayout p)
    {
        var (sets, size) = (p.CullSets, p.CullSetSize);
        _queue.WriteBuffer(_cullSetBuffer, 0, packet.Slice(p.CullOffset, sets * size * 4));
        if (_cullCounts.Length < sets) _cullCounts = new uint[sets];
        for (var i = 0; i < sets; i++)
        {
            _queue.WriteBuffer(_cullUniform!, (ulong)i * UniformStep, packet.Slice(p.CullOffset + i * size * 4, size * 4));
            _cullCounts[i] = words[p.CullOffset / 4 + i * size + 1];
        }
        _queue.WriteBuffer(_argsBuffer, 0, packet.Slice(p.ArgsOffset, p.CullArgs * (int)ArgsBytes));
        for (int r = 0, o = p.RecordOffset; r < p.RecordRuns; r++)
        {
            var (first, count) = (words[o / 4], (int)words[o / 4 + 1]);
            _queue.WriteBuffer(_recordBuffer, first * RecordBytes, packet.Slice(o + 8, count * (int)RecordBytes));
            o += 8 + count * (int)RecordBytes;
        }
    }

    private ComputePipeline CullPipeline()
    {
        if (_cullPipeline is not null) return _cullPipeline;
        var module = Compile("cull", _shaders["cull"]);
        BindGroupLayoutEntry Layout(uint binding, BufferBindingType type, bool dynamic = false) => new()
        {
            Binding = binding, Visibility = ShaderStage.Compute,
            Buffer = new BufferBindingLayout { Type = type, HasDynamicOffset = dynamic, MinBindingSize = dynamic ? CullSetBytes : 0 }
        };
        _cullLayout = _device.CreateBindGroupLayout(new BindGroupLayoutDescriptor
        {
            Entries = [Layout(0, BufferBindingType.Uniform), Layout(1, BufferBindingType.Uniform, true), Layout(2, BufferBindingType.ReadOnlyStorage),
                Layout(3, BufferBindingType.Storage), Layout(4, BufferBindingType.Storage)]
        });
        var descriptor = new ComputePipelineDescriptor
        {
            Layout = _device.CreatePipelineLayout(new PipelineLayoutDescriptor { BindGroupLayouts = [_cullLayout] }),
            Compute = new ComputeState { Module = module, EntryPoint = "cull" }
        };
        return _cullPipeline = _device.CreateComputePipelineSync(in descriptor);
    }

    // The culling compute pass (pass graph operation Cull): one dispatch per set over its uploaded instances.
    private void CullPass(CommandEncoder encoder, RenderPassKind kind, int sets)
    {
        var pipeline = CullPipeline();
        Buffer?[] key = [_globalsBuffer, _cullUniform, _recordBuffer, _instanceBuffer, _argsBuffer];
        if (_cullGroup is null || !key.AsSpan().SequenceEqual(_cullGroupKey))
        {
            _cullGroup = _device.CreateBindGroup(new BindGroupDescriptor
            {
                Layout = _cullLayout!,
                Entries = [Entry(0, _globalsBuffer), new BindGroupEntry { Binding = 1, Buffer = _cullUniform!, Size = CullSetBytes }, Entry(2, _recordBuffer),
                    Entry(3, _instanceBuffer!), Entry(4, _argsBuffer)]
            });
            _cullGroupKey = key;
        }
        var pass = BeginCompute(encoder, kind);
        pass.SetPipeline(pipeline);
        Span<uint> offset = stackalloc uint[1];
        for (var i = 0; i < sets; i++)
        {
            var count = _cullCounts[i];
            if (count == 0) continue;
            offset[0] = (uint)((ulong)i * UniformStep);
            pass.SetBindGroup(0, _cullGroup, offset);
            pass.DispatchWorkgroups((count + Workgroup - 1) / Workgroup, 1, 1);
        }
        pass.End();
    }
}

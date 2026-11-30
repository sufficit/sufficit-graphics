using WebGpuSharp;
using Buffer = WebGpuSharp.Buffer;

namespace Sufficit.Graphics.WebGpu.Native;

// Port of sufficit-graphics-webgpu-water.js: water, planar reflection and rain resources (C# decides; this only builds GPU objects).
internal sealed partial class NativeExecutor
{
    private readonly List<RenderPipeline?> _reflectionPipelines = [];
    private readonly List<Buffer> _waterBuffers = [];
    private BindGroupLayout _waterLayout = null!;
    private RenderPipeline _waterPipeline = null!, _rainPipeline = null!;
    private Sampler _waterSampler = null!;
    private Buffer _reflectionGlobals = null!;

    private void InitWater()
    {
        _waterLayout = _device.CreateBindGroupLayout(new BindGroupLayoutDescriptor
        {
            Entries = [
                UniformEntry(0, ShaderStage.Vertex | ShaderStage.Fragment), TextureEntry(1, TextureSampleType.Float, TextureViewDimension.D2),
                TextureEntry(2, TextureSampleType.Depth, TextureViewDimension.D2, _samples > 1), TextureEntry(3, TextureSampleType.Float, TextureViewDimension.D2),
                SamplerEntry(4, SamplerBindingType.Filtering)]
        });
        var module = Compile("water", WgslShaders.Water(_samples > 1));
        var readOnlyDepth = new DepthStencilState { Format = _depthFormat, DepthWriteEnabled = OptionalBool.False, DepthCompare = _depthCompare };
        _waterPipeline = _device.CreateRenderPipelineSync(new RenderPipelineDescriptor
        {
            Layout = _device.CreatePipelineLayout(new PipelineLayoutDescriptor { BindGroupLayouts = [_layout0, _waterLayout] }),
            Vertex = new() { Module = module, EntryPoint = "vsWater", Buffers = VertexLayout() },
            Fragment = new FragmentState { Module = module, EntryPoint = "fsWater", Targets = [new() { Format = Hdr }] },
            Primitive = new() { Topology = WebGpuSharp.PrimitiveTopology.TriangleList, CullMode = CullMode.None },
            DepthStencil = readOnlyDepth,
            Multisample = new() { Count = (uint)_samples }
        });
        _waterSampler = CreateSampler(FilterMode.Linear, AddressMode.ClampToEdge, AddressMode.ClampToEdge, mipmaps: false);
        _reflectionGlobals = CreateBuffer(4096, BufferUsage.Uniform | BufferUsage.CopyDst);
        var rain = Compile("rain", WgslShaders.Rain);
        _rainPipeline = _device.CreateRenderPipelineSync(new RenderPipelineDescriptor
        {
            Layout = _device.CreatePipelineLayout(new PipelineLayoutDescriptor { BindGroupLayouts = [_layout0] }),
            Vertex = new() { Module = rain, EntryPoint = "vsRain" },
            Fragment = new FragmentState { Module = rain, EntryPoint = "fsRain", Targets = [new() { Format = Hdr, Blend = AlphaBlend }] },
            Primitive = new() { Topology = WebGpuSharp.PrimitiveTopology.TriangleList, CullMode = CullMode.None },
            DepthStencil = readOnlyDepth,
            Multisample = new() { Count = (uint)_samples }
        });
    }

    // Rain streaks: drops are generated in the vertex shader; only the count comes from C#.
    private void DrawRain(RenderPassEncoder pass, uint drops)
    {
        if (drops == 0) return;
        pass.SetPipeline(_rainPipeline);
        pass.SetBindGroup(0, _bindGroup0!);
        pass.Draw(6, drops);
    }

    // Same pipeline as the main pass, but for the mirror: reflected geometry flips the winding, and the target is single-sampled.
    private void CreateReflectionPipeline(int id, bool blend, bool cull, string topology) =>
        Put(_reflectionPipelines, id, _device.CreateRenderPipelineSync(new RenderPipelineDescriptor
        {
            Layout = _pipelineLayout,
            Vertex = new() { Module = _module, EntryPoint = "vs", Buffers = VertexLayout() },
            Fragment = new FragmentState { Module = _module, EntryPoint = "fs", Targets = [new() { Format = Hdr }] },
            Primitive = Primitive(topology, cull, FrontFace.CW),
            DepthStencil = new DepthStencilState
            {
                Format = _depthFormat, DepthWriteEnabled = blend ? OptionalBool.False : OptionalBool.True, DepthCompare = _depthCompare
            }
        }));

    private void ReflectionPass(CommandEncoder encoder, ReadOnlySpan<uint> words, int from, int count, int drawSize)
    {
        var target = _target!;
        var pass = BeginPass(encoder, RenderPassKind.Reflection, new RenderPassDescriptor
        {
            ColorAttachments = [new() { View = target.Reflection.CreateView(), ClearValue = Transparent, LoadOp = LoadOp.Clear, StoreOp = StoreOp.Store }],
            DepthStencilAttachment = new RenderPassDepthStencilAttachment
            {
                View = target.ReflectionDepth.CreateView(), DepthClearValue = FrameBuilder.DepthClear, DepthLoadOp = LoadOp.Clear, DepthStoreOp = StoreOp.Discard
            }
        });
        pass.SetBindGroup(0, _bindGroup0Reflection!);
        DrawList(pass, words, from, count, drawSize, _reflectionPipelines);
        pass.End();
    }

    private void DrawWater(RenderPassEncoder pass, ReadOnlySpan<byte> packet, ReadOnlySpan<uint> words, int offset, int waters, int blockWords)
    {
        var target = _target!;
        pass.SetPipeline(_waterPipeline);
        pass.SetBindGroup(0, _bindGroup0!);
        for (var i = 0; i < waters; i++)
        {
            var start = offset + i * blockWords * 4;
            if (_waterBuffers.Count <= i) _waterBuffers.Add(CreateBuffer((ulong)blockWords * 4, BufferUsage.Uniform | BufferUsage.CopyDst));
            _queue.WriteBuffer(_waterBuffers[i], 0, packet.Slice(start, blockWords * 4));
            var group = _device.CreateBindGroup(new BindGroupDescriptor
            {
                Layout = _waterLayout,
                Entries = [Entry(0, _waterBuffers[i]), Entry(1, target.SceneColor.CreateView()), Entry(2, target.Depth.CreateView()),
                    Entry(3, target.Reflection.CreateView()), Entry(4, _waterSampler)]
            });
            var mesh = _meshes[(int)words[start / 4]]!;
            pass.SetBindGroup(1, group);
            for (var slot = 0; slot < mesh.Vertex.Length; slot++) pass.SetVertexBuffer((uint)slot, mesh.Vertex[slot]);
            pass.SetIndexBuffer(mesh.Index, IndexFormat.Uint32);
            pass.DrawIndexed(mesh.IndexCount, 1, 0, 0, words[start / 4 + 1]);
        }
    }
}

using WebGpuSharp;

namespace Sufficit.Graphics.WebGpu.Native;

internal sealed partial class NativeExecutor
{
    private RenderPipeline TintPipeline()
    {
        var multiply = new BlendComponent { SrcFactor = BlendFactor.Zero, DstFactor = BlendFactor.Src };
        return _device.CreateRenderPipelineSync(new RenderPipelineDescriptor
        {
            Layout = _device.CreatePipelineLayout(new PipelineLayoutDescriptor { BindGroupLayouts = [_layout0, _layout1, _layout2Tint] }),
            Vertex = new() { Module = _module, EntryPoint = "vsShadowTint", Buffers = VertexLayout() },
            Fragment = new FragmentState
            {
                Module = _module, EntryPoint = "fsShadowTint",
                Targets = [new() { Format = _tintFormat, Blend = new BlendState { Color = multiply, Alpha = multiply } }]
            },
            Primitive = new() { Topology = WebGpuSharp.PrimitiveTopology.TriangleList, CullMode = CullMode.None }
        });
    }

    // Transmissive shadows: tint layers sized from the header, and the buffer the scene shader reads them from (table, then
    // the layers row by row). True when the buffer was replaced (the scene bind groups must be rebuilt). A size of 0 releases
    // the layers and shrinks the buffer back (C# decides when, see FrameBuilder.ShadowResidency).
    private bool TintTargets(uint size, int layers, int tableWords)
    {
        if (size == 0)
        {
            if (_tintMap is null) return false;
            _tintMap.Destroy();
            _tintMap = null;
            _tintBuffer.Destroy();
            _tintBuffer = CreateBuffer(256, BufferUsage.Storage | BufferUsage.CopyDst);
            return true;
        }
        if (layers == 0) return false;
        if (_tintMap is null || _tintMap.GetWidth() != size || _tintMap.GetDepthOrArrayLayers() < layers)
        {
            _tintMap?.Destroy();
            _tintMap = CreateTexture(size, size, (uint)layers, _tintFormat, TextureUsage.RenderAttachment | TextureUsage.CopySrc);
        }
        var bytes = (ulong)tableWords * 4 + _tintMap.GetDepthOrArrayLayers() * (ulong)size * size * 4;
        if (_tintBuffer.GetSize() >= bytes) return false;
        _tintBuffer.Destroy();
        _tintBuffer = CreateBuffer(bytes, BufferUsage.Storage | BufferUsage.CopyDst);
        return true;
    }

    // Draws one shadow pass's transmissive casters into its tint layer (they test against the opaque maps in the shader).
    private int TintPass(CommandEncoder encoder, TextureView target, int passIndex, ReadOnlySpan<uint> words, int o, int count, int shadowDrawSize)
    {
        var pass = BeginPass(encoder, RenderPassKind.TransmissiveShadow, new RenderPassDescriptor
        {
            ColorAttachments = [new() { View = target, ClearValue = new Color { R = 1, G = 1, B = 1, A = 1 }, LoadOp = LoadOp.Clear, StoreOp = StoreOp.Store }]
        });
        pass.SetPipeline(_tintPipeline);
        pass.SetBindGroup(0, _bindGroup0!);
        var offset = (uint)(passIndex * 256);
        pass.SetBindGroup(2, _tintPassGroup!, [offset, offset]);
        for (var i = 0; i < count; i++, o += shadowDrawSize)
        {
            var (m, material, first, instances) = ((int)words[o + 1], (int)words[o + 2], words[o + 3], words[o + 4]);
            pass.SetBindGroup(1, _materials[material]!);
            var mesh = _meshes[m]!;
            for (var slot = 0; slot < mesh.Vertex.Length; slot++) pass.SetVertexBuffer((uint)slot, mesh.Vertex[slot]);
            pass.SetIndexBuffer(mesh.Index, IndexFormat.Uint32);
            pass.DrawIndexed(mesh.IndexCount, instances, 0, 0, first);
        }
        pass.End();
        return o;
    }
}

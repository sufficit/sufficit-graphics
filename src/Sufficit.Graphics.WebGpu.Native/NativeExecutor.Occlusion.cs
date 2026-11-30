using WebGpuSharp;

namespace Sufficit.Graphics.WebGpu.Native;

// Port of initOcclusion(), occlusionTarget() and occlusionPass() in sufficit-graphics-webgpu-water.js: C# decides whether
// the ambient occlusion runs, its resolution divisor (pass graph argument) and its samples (globals); the executor keeps an
// rg16float target of that size (occlusion, surface distance) that the output pass reads.
internal sealed partial class NativeExecutor
{
    private const TextureFormat OcclusionFormat = TextureFormat.RG16Float;
    private RenderPipeline _occlusionPipeline = null!;
    private Texture _occlusionStandIn = null!;
    private Texture? _occlusion;
    private BindGroup[]? _occlusionGroup;

    private void InitOcclusion()
    {
        var module = Compile("occlusion", _shaders["occlusion"]);
        _occlusionPipeline = _device.CreateRenderPipelineSync(new RenderPipelineDescriptor
        {
            Layout = null,
            Vertex = new() { Module = module, EntryPoint = "vsOcclusion" },
            Fragment = new FragmentState { Module = module, EntryPoint = "fsOcclusion", Targets = [new() { Format = OcclusionFormat }] }
        });
        _occlusionStandIn = CreateTexture(1, 1, 1, OcclusionFormat, TextureUsage.TextureBinding);
    }

    // The target is sized from the output and the divisor; a new one rebuilds the output group, which binds it.
    private Texture OcclusionTarget(uint scale)
    {
        var target = _target!;
        var (w, h) = (Math.Max(1, (target.Width + scale - 1) / scale), Math.Max(1, (target.Height + scale - 1) / scale));
        if (_occlusion is { } current && current.GetWidth() == w && current.GetHeight() == h) return current;
        _occlusion?.Destroy();
        _occlusion = CreateTexture(w, h, 1, OcclusionFormat, TextureUsage.RenderAttachment | TextureUsage.TextureBinding);
        (_occlusionGroup, _outputGroup) = (null, null);
        return _occlusion;
    }

    // Called by Resize and Dispose: the next occlusion pass allocates the target again.
    private void ReleaseOcclusion()
    {
        _occlusion?.Destroy();
        (_occlusion, _occlusionGroup) = (null, null);
    }

    private void OcclusionPass(CommandEncoder encoder, uint scale)
    {
        var occlusion = OcclusionTarget(Math.Max(1, scale));
        _occlusionGroup ??= [
            _device.CreateBindGroup(new BindGroupDescriptor { Layout = _occlusionPipeline.GetBindGroupLayout(0), Entries = [Entry(0, _globalsBuffer)] }),
            _device.CreateBindGroup(new BindGroupDescriptor { Layout = _occlusionPipeline.GetBindGroupLayout(1), Entries = [Entry(0, _target!.Depth.CreateView())] })];
        var pass = BeginPass(encoder, RenderPassKind.AmbientOcclusion, new RenderPassDescriptor
        {
            ColorAttachments = [new() { View = occlusion.CreateView(), LoadOp = LoadOp.Clear, StoreOp = StoreOp.Store, ClearValue = new Color { R = 1, G = 0, B = 0, A = 0 } }]
        });
        pass.SetPipeline(_occlusionPipeline);
        pass.SetBindGroup(0, _occlusionGroup[0]);
        pass.SetBindGroup(1, _occlusionGroup[1]);
        pass.Draw(3);
        pass.End();
    }
}

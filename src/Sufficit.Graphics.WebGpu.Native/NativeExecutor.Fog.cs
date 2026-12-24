using WebGpuSharp;

namespace Sufficit.Graphics.WebGpu.Native;

// Port of fogPass() in sufficit-graphics-webgpu.js: C# decides whether the fog has a pass of its own and its resolution
// divisor (pass graph argument); the executor keeps an rgba16float target of that size that the output pass reads.
internal sealed partial class NativeExecutor
{
    private RenderPipeline? _fogPipeline;
    private Texture _fogStandIn = null!;
    private Texture? _fog;
    private BindGroup[]? _fogGroup;

    private void ReleaseFog()
    {
        _fog?.Destroy();
        (_fog, _fogGroup) = (null, null);
    }

    private void FogPass(CommandEncoder encoder, uint scale)
    {
        var target = _target!;
        scale = Math.Max(1, scale);
        var (w, h) = ((target.Width + scale - 1) / scale, (target.Height + scale - 1) / scale);
        if (_fog is null || _fog.GetWidth() != w || _fog.GetHeight() != h)
        {
            _fog?.Destroy();
            _fog = CreateTexture(w, h, 1, Hdr, TextureUsage.RenderAttachment | TextureUsage.TextureBinding);
            _outputGroup = null;
        }
        _fogPipeline ??= _device.CreateRenderPipelineSync(new RenderPipelineDescriptor
        {
            Layout = null,
            Vertex = new() { Module = _outputModule, EntryPoint = "vsOutput" },
            Fragment = new FragmentState { Module = _outputModule, EntryPoint = "fsFog", Targets = [new() { Format = Hdr }] }
        });
        // Whatever replaces a resource both passes bind drops the output group; the output pass drops this one when it rebuilds its own.
        if (_outputGroup is null) _fogGroup = null;
        _fogGroup ??= [
            _device.CreateBindGroup(new BindGroupDescriptor
            {
                Layout = _fogPipeline.GetBindGroupLayout(0),
                Entries = [Entry(0, _globalsBuffer), Entry(5, ShadowView(_shadowMap)), Entry(6, _shadowSampler), Entry(12, ShadowView(_pointShadowMap)),
                    Entry(13, ShadowView(_spotShadowMap)), Entry(14, _localLightBuffer!), Entry(15, _clusterBuffer!)]
            }),
            _device.CreateBindGroup(new BindGroupDescriptor { Layout = _fogPipeline.GetBindGroupLayout(1), Entries = [Entry(1, target.Depth.CreateView())] })];
        var pass = BeginPass(encoder, RenderPassKind.Fog, new RenderPassDescriptor
        {
            ColorAttachments = [new() { View = _fog.CreateView(), LoadOp = LoadOp.Clear, StoreOp = StoreOp.Store, ClearValue = Transparent }]
        });
        pass.SetPipeline(_fogPipeline);
        pass.SetBindGroup(0, _fogGroup[0]);
        pass.SetBindGroup(1, _fogGroup[1]);
        pass.Draw(3);
        pass.End();
    }
}

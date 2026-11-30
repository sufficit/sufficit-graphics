using WebGpuSharp;

namespace Sufficit.Graphics.WebGpu.Native;

internal sealed partial class NativeExecutor
{
    // Shadow arrays sized from the header: cascade layers at the configured size, point-light faces at their own size. C#
    // allocates them lazily: 0 layers releases an array, and the scene binds the 1x1 stand-in in its place (ShadowView).
    private void ShadowTargets(uint cascadeLayers, uint pointSize, uint pointLayers, uint spotSize, uint spotLayers)
    {
        _shadowMap = ShadowTarget(_shadowMap, _shadowSize, cascadeLayers, _cascadeFormat);
        _pointShadowMap = ShadowTarget(_pointShadowMap, pointSize, pointLayers, _localFormat);
        _spotShadowMap = ShadowTarget(_spotShadowMap, spotSize, spotLayers, _localFormat);
    }

    private Texture? ShadowTarget(Texture? texture, uint width, uint layers, TextureFormat format)
    {
        if (layers == 0)
        {
            if (texture is null) return null;
            texture.Destroy();
            (_bindGroup0, _outputGroup) = (null, null);
            return null;
        }
        if (texture is not null && texture.GetWidth() == width && texture.GetDepthOrArrayLayers() == layers) return texture;
        texture?.Destroy();
        (_bindGroup0, _outputGroup) = (null, null);
        return CreateTexture(width, width, layers, format, TextureUsage.RenderAttachment | TextureUsage.TextureBinding);
    }

    // A shadow array as bound by the scene: the stand-in while it is not allocated.
    private TextureView ShadowView(Texture? texture) => ViewOf(texture ?? _shadowStandIn, TextureViewDimension.D2Array);

    // Draws one shadow pass's casters into a depth layer; masked casters cut their silhouette. Returns the next word.
    private int ShadowPass(CommandEncoder encoder, RenderPassKind kind, TextureView target, RenderPipeline[] pipelines, int passIndex, ReadOnlySpan<uint> words,
        int o, int count, int shadowDrawSize)
    {
        var pass = BeginPass(encoder, kind, new RenderPassDescriptor
        {
            ColorAttachments = [],
            DepthStencilAttachment = new RenderPassDepthStencilAttachment
            {
                View = target, DepthClearValue = 1, DepthLoadOp = LoadOp.Clear, DepthStoreOp = StoreOp.Store
            }
        });
        pass.SetBindGroup(0, _bindGroup0Shadow!);
        pass.SetBindGroup(1, _materials[0]!);
        pass.SetBindGroup(2, _shadowPassGroup!, (uint)(passIndex * 256));
        var pipeline = -1;
        for (var i = 0; i < count; i++, o += shadowDrawSize)
        {
            var (p, m, material, first, instances) = ((int)words[o], (int)words[o + 1], (int)words[o + 2], words[o + 3], words[o + 4]);
            if (p != pipeline) { pass.SetPipeline(pipelines[p]); pipeline = p; }
            pass.SetBindGroup(1, _materials[p != 0 ? material : 0]!);
            var mesh = _meshes[m]!;
            for (var slot = 0; slot < mesh.Vertex.Length; slot++) pass.SetVertexBuffer((uint)slot, mesh.Vertex[slot]);
            pass.SetIndexBuffer(mesh.Index, IndexFormat.Uint32);
            pass.DrawIndexed(mesh.IndexCount, instances, 0, 0, first);
        }
        pass.End();
        return o;
    }

    // Replays draws [from, from + count) with the given pipeline table, skipping redundant state changes.
    private void DrawList(RenderPassEncoder pass, ReadOnlySpan<uint> words, int from, int count, int drawSize, List<RenderPipeline?> pipelines)
    {
        int pipeline = -1, material = -1, meshId = -1;
        for (int i = 0, o = from; i < count; i++, o += drawSize)
        {
            var (p, m, mat, first, instances) = ((int)words[o], (int)words[o + 1], (int)words[o + 2], words[o + 3], words[o + 4]);
            if (p != pipeline) { pass.SetPipeline(pipelines[p]!); pipeline = p; }
            if (mat != material) { pass.SetBindGroup(1, _materials[mat]!); material = mat; }
            var mesh = _meshes[m]!;
            if (m != meshId)
            {
                for (var slot = 0; slot < mesh.Vertex.Length; slot++) pass.SetVertexBuffer((uint)slot, mesh.Vertex[slot]);
                pass.SetIndexBuffer(mesh.Index, IndexFormat.Uint32);
                meshId = m;
            }
            pass.DrawIndexed(mesh.IndexCount, instances, 0, 0, first);
        }
    }
}

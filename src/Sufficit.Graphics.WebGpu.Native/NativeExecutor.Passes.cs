using WebGpuSharp;

namespace Sufficit.Graphics.WebGpu.Native;

internal sealed partial class NativeExecutor
{
    // Shadow arrays sized from the header: cascade layers at the configured size; spot and point-light layers at theirs.
    private void ShadowTargets(uint cascadeLayers, uint pointSize, uint pointLayers, uint spotSize, uint spotLayers)
    {
        var usage = TextureUsage.RenderAttachment | TextureUsage.TextureBinding;
        if (_shadowMap is null || _shadowMap.GetDepthOrArrayLayers() != cascadeLayers)
        {
            _shadowMap?.Destroy();
            _shadowMap = CreateTexture(_shadowSize, _shadowSize, cascadeLayers, _cascadeFormat, usage);
            (_bindGroup0, _outputGroup) = (null, null);
        }
        if (_pointShadowMap is null || _pointShadowMap.GetWidth() != pointSize || _pointShadowMap.GetDepthOrArrayLayers() != pointLayers)
        {
            _pointShadowMap?.Destroy();
            _pointShadowMap = CreateTexture(pointSize, pointSize, pointLayers, _localFormat, usage);
            (_bindGroup0, _outputGroup) = (null, null);
        }
        if (_spotShadowMap is null || _spotShadowMap.GetWidth() != spotSize || _spotShadowMap.GetDepthOrArrayLayers() != spotLayers)
        {
            _spotShadowMap?.Destroy();
            _spotShadowMap = CreateTexture(spotSize, spotSize, spotLayers, _localFormat, usage);
            (_bindGroup0, _outputGroup) = (null, null);
        }
    }

    // Draws one shadow pass's casters into a depth layer; masked casters cut their silhouette. Returns the next word.
    private int ShadowPass(CommandEncoder encoder, TextureView target, RenderPipeline[] pipelines, int passIndex, ReadOnlySpan<uint> words, int o, int count,
        int shadowDrawSize)
    {
        var pass = encoder.BeginRenderPass(new RenderPassDescriptor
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

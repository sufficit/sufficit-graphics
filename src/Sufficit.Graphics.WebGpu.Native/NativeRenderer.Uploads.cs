using System.Runtime.InteropServices;

namespace Sufficit.Graphics.WebGpu.Native;

public sealed partial class NativeRenderer
{
    // Uploads everything beyond the cursors, in the browser renderer's order: textures, materials, meshes, morph deltas,
    // pipelines (see WebGpuRenderer.UploadPendingAsync).
    private void UploadPending(GpuResources resources)
    {
        for (var i = _uploaded.Textures; i < resources.Textures.Count; i++)
        {
            if (resources.IsTextureReleased(i)) continue;
            var (texture, srgb) = (resources.Textures[i].Texture, resources.Textures[i].Srgb);
            _executor.CreateTexture(i, texture.Image.Data.Span, texture.Image.MimeType, srgb, (int)texture.Sampler.WrapS, (int)texture.Sampler.WrapT,
                texture.Sampler.MagFilter == Assets.TextureFilter.Nearest, Label(GpuLabels.Texture, i, resources));
        }
        // Edited materials are created again under the same id; new ones follow.
        foreach (var id in resources.ChangedMaterials)
            if (id < _uploaded.Materials) _executor.CreateMaterial(id, resources.Materials[id].Uniform, resources.Materials[id].Textures, Label(GpuLabels.Material, id, resources));
        resources.ChangedMaterials.Clear();
        for (var i = _uploaded.Materials; i < resources.Materials.Count; i++)
            if (!resources.IsMaterialReleased(i)) _executor.CreateMaterial(i, resources.Materials[i].Uniform, resources.Materials[i].Textures, Label(GpuLabels.Material, i, resources));
        for (var i = _uploaded.Meshes; i < resources.Meshes.Count; i++)
        {
            if (resources.IsMeshReleased(i)) continue;
            var s = VertexStreams.Build(resources.Meshes[i]);
            _executor.CreateMesh(i, [s.Positions, s.Normals, s.Uvs, s.Colors, s.Joints, s.Weights, s.Tangents], s.Indices, s.IndexCount, Label(GpuLabels.Mesh, i, resources));
        }
        // Morph deltas live in one buffer: it is sent again whenever it grew (and once after a load, even when empty).
        if (resources.MorphDeltas.Count != _uploaded.Morph || _uploaded.Meshes == 0)
            _executor.CreateMorph(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(resources.MorphDeltas)));
        for (var i = _uploaded.Pipelines; i < resources.Pipelines.Count; i++)
        {
            var key = resources.Pipelines[i];
            _executor.CreatePipeline(i, key.Blend, key.Cull, key.Topology, key.Mask, Label(GpuLabels.Pipeline, i, resources));
        }
        // Released ids are skipped above; the GPU objects of earlier ones stay until the next Load.
        resources.PendingMeshReleases.Clear();
        resources.PendingMaterialReleases.Clear();
        resources.PendingTextureReleases.Clear();
        _uploaded = (resources.Textures.Count, resources.Materials.Count, resources.Meshes.Count, resources.Pipelines.Count, resources.MorphDeltas.Count);
    }

    // Debug labels only when NativeRendererOptions.Labels is on.
    private string? Label(Func<int, GpuResources, string> label, int id, GpuResources resources) => _options.Labels ? label(id, resources) : null;
}

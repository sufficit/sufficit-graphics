using System.Runtime.InteropServices;

namespace Sufficit.Graphics.WebGpu.Native;

public sealed partial class NativeRenderer
{
    // Uploads everything beyond the cursors, in the browser renderer's order: textures, materials, meshes, morph deltas,
    // pipelines (see WebGpuRenderer.UploadPendingAsync).
    private void UploadPending(GpuResources resources)
    {
        using var activity = HasPending(resources) ? WebGpuTelemetry.Source.StartActivity("graphics.upload") : null;
        long bytes = 0;
        for (var i = _uploaded.Textures; i < resources.Textures.Count; i++)
        {
            if (resources.IsTextureReleased(i)) continue;
            var (texture, srgb) = (resources.Textures[i].Texture, resources.Textures[i].Srgb);
            bytes += texture.Image.Data.Length;
            // Larger than the device allows: C# picks the size to decode to (or a white texel) and says so.
            var (data, mime, width, height) = TextureSizeLimit.Plan(i, texture.Image, srgb, _maxTextureDimension, WebGpuDiagnosticSource.Native, out var tooLarge);
            if (tooLarge is not null) _log.Report(tooLarge);
            _recorder?.Texture(i, data.Span, mime, srgb, (int)texture.Sampler.WrapS, (int)texture.Sampler.WrapT,
                texture.Sampler.MagFilter == Assets.TextureFilter.Nearest, width, height);
            _executor.CreateTexture(i, data.Span, mime, srgb, (int)texture.Sampler.WrapS, (int)texture.Sampler.WrapT,
                texture.Sampler.MagFilter == Assets.TextureFilter.Nearest, Label(GpuLabels.Texture, i, resources), width, height);
        }
        // Raw images edited in place: their texels go into the textures the materials already bind.
        foreach (var id in resources.PendingTextureUpdates)
        {
            if (id >= _uploaded.Textures || resources.IsTextureReleased(id)) continue;
            var (texture, srgb) = (resources.Textures[id].Texture, resources.Textures[id].Srgb);
            var (data, mime, width, height) = TextureSizeLimit.Plan(id, texture.Image, srgb, _maxTextureDimension, WebGpuDiagnosticSource.Native, out _);
            bytes += data.Length;
            _recorder?.TextureUpdate(id, data.Span, mime, width, height);
            _executor.UpdateTexture(id, data.Span, mime, width, height);
        }
        resources.PendingTextureUpdates.Clear();
        // Edited materials are created again under the same id; new ones follow.
        foreach (var id in resources.ChangedMaterials)
            if (id < _uploaded.Materials && RecordMaterial(id, resources)) _executor.CreateMaterial(id, resources.Materials[id].Uniform, resources.Materials[id].Textures, Label(GpuLabels.Material, id, resources));
        resources.ChangedMaterials.Clear();
        for (var i = _uploaded.Materials; i < resources.Materials.Count; i++)
            if (!resources.IsMaterialReleased(i) && RecordMaterial(i, resources)) _executor.CreateMaterial(i, resources.Materials[i].Uniform, resources.Materials[i].Textures, Label(GpuLabels.Material, i, resources));
        for (var i = _uploaded.Meshes; i < resources.Meshes.Count; i++)
        {
            if (resources.IsMeshReleased(i)) continue;
            var s = resources.Streams(i);
            bytes += VertexStreams.Bytes(s);
            byte[][] streams = [s.Positions, s.Normals, s.Uvs, s.Colors, s.Joints, s.Weights, s.Tangents];
            _recorder?.Mesh(i, streams, s.Indices, s.IndexCount);
            _executor.CreateMesh(i, streams, s.Indices, s.IndexCount, Label(GpuLabels.Mesh, i, resources));
        }
        // Morph deltas live in one buffer: it is sent again whenever it grew (and once after a load, even when empty).
        if (resources.MorphDeltas.Count != _uploaded.Morph || _uploaded.Meshes == 0)
        {
            _recorder?.Morph(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(resources.MorphDeltas)));
            _executor.CreateMorph(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(resources.MorphDeltas)));
        }
        for (var i = _uploaded.Pipelines; i < resources.Pipelines.Count; i++)
        {
            var key = resources.Pipelines[i];
            _recorder?.Pipeline(i, key.Blend, key.Cull, key.Topology, key.Mask, resources.Geometry == DebugGeometry.Overdraw, (uint)key.Features);
            _executor.CreatePipeline(i, key.Blend, key.Cull, key.Topology, key.Mask, Label(GpuLabels.Pipeline, i, resources), resources.Geometry == DebugGeometry.Overdraw,
                (uint)key.Features);
        }
        // Released ids are skipped above; the GPU objects of earlier ones stay until the next Load.
        resources.PendingMeshReleases.Clear();
        resources.PendingMaterialReleases.Clear();
        resources.PendingTextureReleases.Clear();
        WebGpuTelemetry.Uploaded(bytes);
        _uploaded = (resources.Textures.Count, resources.Materials.Count, resources.Meshes.Count, resources.Pipelines.Count, resources.MorphDeltas.Count);
    }

    // Records a material call while a capture is pending (always true, so it can guard the executor call it precedes).
    private bool RecordMaterial(int id, GpuResources resources)
    {
        _recorder?.Material(id, resources.Materials[id].Uniform, resources.Materials[id].Textures);
        return true;
    }

    // Debug labels only when NativeRendererOptions.Labels is on.
    private string? Label(Func<int, GpuResources, string> label, int id, GpuResources resources) => _options.Labels ? label(id, resources) : null;

    // Something is beyond the cursors (the upload trace starts only then, so steady frames start nothing).
    private bool HasPending(GpuResources r) => r.Textures.Count != _uploaded.Textures || r.Materials.Count != _uploaded.Materials
        || r.Meshes.Count != _uploaded.Meshes || r.Pipelines.Count != _uploaded.Pipelines || r.MorphDeltas.Count != _uploaded.Morph
        || r.ChangedMaterials.Count > 0 || r.PendingTextureUpdates.Count > 0 || _uploaded.Meshes == 0;
}

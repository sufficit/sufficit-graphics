using System.Runtime.InteropServices;
using Microsoft.JSInterop;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

public sealed partial class WebGpuRenderer
{
    private GpuResources? _resources;
    // The device's maxTextureDimension2D (read after the device is created or recreated).
    private int _maxTextureDimension = TextureSizeLimit.Default;
    // How much of each resource list the executor already has.
    private (int Textures, int Materials, int Meshes, int Pipelines, int Morph) _uploaded;

    // Picks up scene changes and uploads what they need. Completes synchronously when nothing is pending.
    private ValueTask SyncSceneAsync()
    {
        if (_frame is not { } frame || _resources is not { } resources) return ValueTask.CompletedTask;
        frame.Sync();
        return HasPending(resources) ? UploadPendingAsync(resources) : ValueTask.CompletedTask;
    }

    private bool HasPending(GpuResources r) => r.ChangedMaterials.Count > 0 || r.Meshes.Count != _uploaded.Meshes || HasPendingReleases(r)
        || HasNewSurfaces(r) || NeedsAsyncUpload(r);

    private static bool HasPendingReleases(GpuResources r) =>
        r.PendingMeshReleases.Count > 0 || r.PendingMaterialReleases.Count > 0 || r.PendingTextureReleases.Count > 0;

    private bool HasNewSurfaces(GpuResources r) => r.Textures.Count != _uploaded.Textures || r.Materials.Count != _uploaded.Materials;

    // Encoded images decode asynchronously; raw texels do not.
    private bool HasNewEncodedTextures(GpuResources r)
    {
        for (var i = _uploaded.Textures; i < r.Textures.Count; i++)
            if (!r.IsTextureReleased(i) && !r.Textures[i].Texture.Image.IsRaw) return true;
        return false;
    }

    // Morph deltas, pipelines and texels edited in place are rare enough to go with the encoded images.
    private bool NeedsAsyncUpload(GpuResources r) => HasNewEncodedTextures(r)
        || r.Pipelines.Count != _uploaded.Pipelines || r.MorphDeltas.Count != _uploaded.Morph || r.PendingTextureUpdates.Count > 0;

    // Edited uniforms (a scrolling texture edits one every frame), new meshes, raw textures and materials, and releases (a
    // streamed world adds and drops blocks while the player walks) are sent without leaving the synchronous frame.
    // False when anything else is pending or the executor cannot be called synchronously: what was not sent stays pending
    // for the asynchronous path.
    private bool TryUploadSynchronously(GpuResources resources)
    {
        // The first upload of a device also creates the morph buffer: it belongs to the asynchronous path.
        if (resources.MaterialBindingsChanged || _uploaded.Meshes == 0 || NeedsAsyncUpload(resources)) return false;
        foreach (var id in resources.ChangedMaterials)
        {
            // Not created yet: it is sent whole below.
            if (id >= _uploaded.Materials) continue;
            if (!_executor.TryUpdateMaterial(id, resources.Materials[id].Uniform)) return false;
            _recorder?.Material(id, resources.Materials[id].Uniform, resources.Materials[id].Textures);
        }
        resources.ChangedMaterials.Clear();
        if (resources.Meshes.Count == _uploaded.Meshes && !HasPendingReleases(resources) && !HasNewSurfaces(resources)) return true;
        long bytes = 0;
        if (!TryCreateSurfaces(resources, ref bytes)) return false;
        for (var i = _uploaded.Meshes; i < resources.Meshes.Count; i++)
        {
            if (!resources.IsMeshReleased(i))
            {
                var s = resources.Streams(i);
                if (!_executor.TryCreateMesh(i, s.Positions, s.Normals, s.Uvs, s.Colors, s.Joints, s.Weights, s.Tangents, s.Indices, s.IndexCount,
                    Label(GpuLabels.Mesh, i, resources))) return false;
                _recorder?.Mesh(i, [s.Positions, s.Normals, s.Uvs, s.Colors, s.Joints, s.Weights, s.Tangents], s.Indices, s.IndexCount);
                bytes += VertexStreams.Bytes(s);
            }
            _uploaded.Meshes = i + 1;
        }
        if (HasPendingReleases(resources))
        {
            if (!_executor.TryRelease(resources.PendingMeshReleases, resources.PendingMaterialReleases, resources.PendingTextureReleases)) return false;
            _recorder?.Release(resources.PendingMeshReleases, resources.PendingMaterialReleases, resources.PendingTextureReleases);
            resources.PendingMeshReleases.Clear();
            resources.PendingMaterialReleases.Clear();
            resources.PendingTextureReleases.Clear();
        }
        WebGpuTelemetry.Uploaded(bytes);
        CheckBudget();
        return true;
    }

    // New raw textures, then the materials that bind them. The cursors advance with each one sent, so the asynchronous
    // path goes on from there after a false.
    private bool TryCreateSurfaces(GpuResources resources, ref long bytes)
    {
        for (var i = _uploaded.Textures; i < resources.Textures.Count; i++)
        {
            if (!resources.IsTextureReleased(i))
            {
                var (texture, srgb) = (resources.Textures[i].Texture, resources.Textures[i].Srgb);
                var (wrapS, wrapT, nearest) = ((int)texture.Sampler.WrapS, (int)texture.Sampler.WrapT, texture.Sampler.MagFilter == TextureFilter.Nearest);
                var (data, mime, width, height) = TextureSizeLimit.Plan(i, texture.Image, srgb, _maxTextureDimension, WebGpuDiagnosticSource.Browser, out var tooLarge);
                if (!_executor.TryCreateRawTexture(i, data, mime, srgb, wrapS, wrapT, nearest, Label(GpuLabels.Texture, i, resources), width, height)) return false;
                if (tooLarge is not null) Report(tooLarge);
                _recorder?.Texture(i, data.Span, mime, srgb, wrapS, wrapT, nearest, width, height);
                bytes += data.Length;
            }
            _uploaded.Textures = i + 1;
        }
        for (var i = _uploaded.Materials; i < resources.Materials.Count; i++)
        {
            if (!resources.IsMaterialReleased(i))
            {
                var material = resources.Materials[i];
                if (!_executor.TryCreateMaterial(i, material.Uniform, material.Textures, Label(GpuLabels.Material, i, resources))) return false;
                _recorder?.Material(i, material.Uniform, material.Textures);
            }
            _uploaded.Materials = i + 1;
        }
        return true;
    }

    // Uploads everything beyond the cursors, in dependency order: textures, materials, meshes, morph deltas, pipelines.
    private async ValueTask UploadPendingAsync(GpuResources resources)
    {
        // Without a device there is nothing to upload to; the first frame of the next one uploads everything.
        if (_replacingDevice) return;
        // A device replaced while this upload waits makes it stale: what it sent is gone, and going on would mix two
        // devices and mark the new one as complete. The next frame starts over from the first id.
        var epoch = _deviceEpoch;
        using var activity = WebGpuTelemetry.Source.StartActivity("graphics.upload");
        long bytes = 0;
        MarkWait(WaitStage.Other);
        // Textures decode in parallel (image decoders, KTX2 workers); materials need all of them, so wait for the batch.
        var textures = new List<Task>();
        for (var i = _uploaded.Textures; i < resources.Textures.Count; i++)
        {
            if (resources.IsTextureReleased(i)) continue;
            var (texture, srgb) = (resources.Textures[i].Texture, resources.Textures[i].Srgb);
            bytes += texture.Image.Data.Length;
            // Larger than the device allows: C# picks the size to decode to (or a white texel) and says so.
            var (data, mime, width, height) = TextureSizeLimit.Plan(i, texture.Image, srgb, _maxTextureDimension, WebGpuDiagnosticSource.Browser, out var tooLarge);
            if (tooLarge is not null) Report(tooLarge);
            _recorder?.Texture(i, data.Span, mime, srgb, (int)texture.Sampler.WrapS, (int)texture.Sampler.WrapT, texture.Sampler.MagFilter == TextureFilter.Nearest, width, height);
            textures.Add(_executor.CreateTextureAsync(i, data.ToArray(), mime, srgb,
                (int)texture.Sampler.WrapS, (int)texture.Sampler.WrapT, texture.Sampler.MagFilter == TextureFilter.Nearest,
                _options.Labels ? GpuLabels.Texture(i, resources) : null, width, height).AsTask());
        }
        await Task.WhenAll(textures);
        if (epoch != _deviceEpoch) return;
        // Raw images edited in place: their texels go into the textures the materials already bind.
        foreach (var id in resources.PendingTextureUpdates)
        {
            if (id >= _uploaded.Textures || resources.IsTextureReleased(id)) continue;
            var (texture, srgb) = (resources.Textures[id].Texture, resources.Textures[id].Srgb);
            var (data, mime, width, height) = TextureSizeLimit.Plan(id, texture.Image, srgb, _maxTextureDimension, WebGpuDiagnosticSource.Browser, out _);
            bytes += data.Length;
            _recorder?.TextureUpdate(id, data.Span, mime, width, height);
            await _executor.UpdateTextureAsync(id, data, mime, width, height);
            if (epoch != _deviceEpoch) return;
        }
        resources.PendingTextureUpdates.Clear();
        MarkWait(WaitStage.Textures);
        // Edited materials are created again under the same id; new ones follow. Materials and meshes are created at once by
        // the executor: where it can be called directly, a scene does not pay an interop round trip for each of them.
        foreach (var id in resources.ChangedMaterials)
            if (id < _uploaded.Materials)
            {
                _recorder?.Material(id, resources.Materials[id].Uniform, resources.Materials[id].Textures);
                var label = Label(GpuLabels.Material, id, resources);
                if (!_executor.TryCreateMaterial(id, resources.Materials[id].Uniform, resources.Materials[id].Textures, label))
                    await _executor.CreateMaterialAsync(id, resources.Materials[id].Uniform, resources.Materials[id].Textures, label);
                if (epoch != _deviceEpoch) return;
            }
        resources.ChangedMaterials.Clear();
        resources.MaterialBindingsChanged = false;
        for (var i = _uploaded.Materials; i < resources.Materials.Count; i++)
            if (!resources.IsMaterialReleased(i))
            {
                _recorder?.Material(i, resources.Materials[i].Uniform, resources.Materials[i].Textures);
                var label = Label(GpuLabels.Material, i, resources);
                if (!_executor.TryCreateMaterial(i, resources.Materials[i].Uniform, resources.Materials[i].Textures, label))
                    await _executor.CreateMaterialAsync(i, resources.Materials[i].Uniform, resources.Materials[i].Textures, label);
                if (epoch != _deviceEpoch) return;
            }
        MarkWait(WaitStage.Materials);
        for (var i = _uploaded.Meshes; i < resources.Meshes.Count; i++)
        {
            if (resources.IsMeshReleased(i)) continue;
            var s = resources.Streams(i);
            bytes += VertexStreams.Bytes(s);
            _recorder?.Mesh(i, [s.Positions, s.Normals, s.Uvs, s.Colors, s.Joints, s.Weights, s.Tangents], s.Indices, s.IndexCount);
            var label = Label(GpuLabels.Mesh, i, resources);
            if (!_executor.TryCreateMesh(i, s.Positions, s.Normals, s.Uvs, s.Colors, s.Joints, s.Weights, s.Tangents, s.Indices, s.IndexCount, label))
                await _executor.CreateMeshAsync(i, s.Positions, s.Normals, s.Uvs, s.Colors, s.Joints, s.Weights, s.Tangents, s.Indices, s.IndexCount, label);
            if (epoch != _deviceEpoch) return;
        }
        // Morph deltas live in one buffer: it is sent again whenever it grew (and once after a load, even when empty).
        if (resources.MorphDeltas.Count != _uploaded.Morph || _uploaded.Meshes == 0)
        {
            _recorder?.Morph(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(resources.MorphDeltas)));
            await _executor.CreateMorphAsync(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(resources.MorphDeltas)).ToArray());
            if (epoch != _deviceEpoch) return;
        }
        MarkWait(WaitStage.Meshes);
        for (var i = _uploaded.Pipelines; i < resources.Pipelines.Count; i++)
        {
            var key = resources.Pipelines[i];
            _recorder?.Pipeline(i, key.Blend, key.Cull, key.Topology, key.Mask, resources.Geometry == DebugGeometry.Overdraw, (uint)key.Features);
            await _executor.CreatePipelineAsync(i, key.Blend, key.Cull, key.Topology, key.Mask, Label(GpuLabels.Pipeline, i, resources),
                resources.Geometry == DebugGeometry.Overdraw, (uint)key.Features);
            if (epoch != _deviceEpoch) return;
        }
        MarkWait(WaitStage.Pipelines);
        // Releases last: materials created above no longer point at the textures being destroyed.
        if (resources.PendingMeshReleases.Count + resources.PendingMaterialReleases.Count + resources.PendingTextureReleases.Count > 0)
        {
            _recorder?.Release(resources.PendingMeshReleases, resources.PendingMaterialReleases, resources.PendingTextureReleases);
            await _executor.ReleaseAsync(resources.PendingMeshReleases, resources.PendingMaterialReleases, resources.PendingTextureReleases);
            if (epoch != _deviceEpoch) return;
            resources.PendingMeshReleases.Clear();
            resources.PendingMaterialReleases.Clear();
            resources.PendingTextureReleases.Clear();
        }
        WebGpuTelemetry.Uploaded(bytes);
        _uploaded = (resources.Textures.Count, resources.Materials.Count, resources.Meshes.Count, resources.Pipelines.Count, resources.MorphDeltas.Count);
        if (_frame is not null) CheckBudget();
    }

    // Debug labels only when WebGpuViewOptions.Labels is on (strings cost interop at load time).
    private string? Label(Func<int, GpuResources, string> label, int id, GpuResources resources) => _options.Labels ? label(id, resources) : null;
}

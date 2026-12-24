namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Computes <see cref="GpuMemory"/> for both renderers from what C# already decided: the resource lists of
/// <see cref="GpuResources"/>, the frame builder's capacities, <see cref="SceneLighting"/> sizes and the canvas. The
/// executors allocate exactly these (see <c>resize</c>, <c>shadowTargets</c> and <c>tintTargets</c> in the JS executor
/// and their ports), so no executor reports anything. Texture and mesh sizes are cached per id; call it about once a
/// second, not per frame.
/// </summary>
internal sealed class GpuMemoryEstimator
{
    private const int VertexBytes = 12 + 12 + 16 + 16 + 16 + 16 + 16;
    private readonly Dictionary<int, long> _textures = [], _meshes = [];
    private GpuResources? _resources;
    private int _maxTextureDimension;

    internal GpuMemory Estimate(GpuResources? resources, FrameBuilder? frame, int width, int height, int samples,
        int cascadeSize, long environment, int maxTextureDimension = 0)
    {
        if (!ReferenceEquals(resources, _resources) || maxTextureDimension != _maxTextureDimension)
        {
            _textures.Clear(); _meshes.Clear();
            (_resources, _maxTextureDimension) = (resources, maxTextureDimension);
        }
        long textures = 0, meshes = 0, buffers = 2L * Math.Max(4096, FrameBuilder.GlobalWords * 4);
        if (resources is not null)
        {
            for (var i = 0; i < resources.Textures.Count; i++)
                if (!resources.IsTextureReleased(i)) textures += Cached(_textures, i, resources, maxTextureDimension, static (r, id, max) => TextureFootprint.Bytes(r.Textures[id].Texture.Image, max));
            for (var i = 0; i < resources.Meshes.Count; i++)
                if (!resources.IsMeshReleased(i)) meshes += Cached(_meshes, i, resources, 0, static (r, id, _) => MeshBytes(r.Meshes[id], r.Geometry == DebugGeometry.Wireframe && !r.WaterMeshes.ContainsValue(id)));
            for (var i = 0; i < resources.Materials.Count; i++)
                if (!resources.IsMaterialReleased(i)) buffers += resources.Materials[i].Uniform.Length;
            buffers += Math.Max(16, resources.MorphDeltas.Count * 4L);
        }
        if (frame is not null) buffers += (long)frame.SlotCapacity * FrameBuilder.ObjectWords * 4;
        // GPU culling (C29): the instance records (48 bytes each) and the culling pass's regions of the instance list.
        if (frame is not null) buffers += (long)frame.CulledSets.RecordCapacity * GpuInstanceSets.RecordWords * 4 + (long)frame.CulledSets.InstanceCapacity * 4;
        return new GpuMemory(textures, meshes, buffers, RenderTargets(width, height, samples, (int)(frame?.OcclusionScale ?? 0), (int)(frame?.FogScale ?? 0)), ShadowMaps(frame, cascadeSize), environment);
    }

    /// <summary>The specular cube with its roughness mips and the BRDF LUT, both half-float RGBA.</summary>
    internal static long EnvironmentBytes(EnvironmentUpload upload) =>
        6 * TextureFootprint.MipChain(upload.SpecularSize, upload.SpecularSize, upload.Roughness.Length, 8) + (long)upload.LutSize * upload.LutSize * 8;

    /// <summary>The 1x1 placeholders bound when there is no environment.</summary>
    internal const long NoEnvironmentBytes = 6 * 8 + 8;

    // Port of the executors' resize: depth, MSAA colour, HDR, the opaque copy with every mip, the half-size reflection and
    // its depth, the half-size bloom chain (six levels at most) and, when the last frame had ambient occlusion, its rg16float
    // target at the frame's resolution divisor.
    internal static long RenderTargets(int width, int height, int samples, int occlusionScale = 0, int fogScale = 0)
    {
        if (width <= 0 || height <= 0) return 0;
        long w = width, h = height, s = samples > 1 ? 4 : 1;
        var (rw, rh) = ((w + 1) / 2, (h + 1) / 2);
        var (bw, bh) = (Math.Max(1, w >> 1), Math.Max(1, h >> 1));
        var bloomLevels = Math.Min(6, (int)Math.Floor(Math.Log2(Math.Max(bw, bh))) + 1);
        return w * h * 4 * s + (s > 1 ? w * h * 8 * s : 0) + w * h * 8 + TextureFootprint.MipChain(w, h, 0, 8) + rw * rh * (8 + 4)
            + TextureFootprint.MipChain(bw, bh, bloomLevels, 8)
            + (occlusionScale > 0 ? (w + occlusionScale - 1) / occlusionScale * ((h + occlusionScale - 1) / occlusionScale) * 4 : 0)
            + (fogScale > 0 ? (w + fogScale - 1) / fogScale * ((h + fogScale - 1) / fogScale) * 8 : 0);
    }

    // The arrays the executors hold (shadowTargets and tintTargets, sized from the packet header): cascade layers at the
    // renderer's map size in 16 bits, spot and point layers in 32-bit float, the tint layers and the buffer the scene shader
    // reads them from. Arrays are allocated on first use and released when not needed (ShadowResidency).
    internal static long ShadowMaps(FrameBuilder? frame, int cascadeSize)
    {
        if (frame is null) return 0;
        long cascade = Math.Max(16, cascadeSize);
        var (spot, point, tint) = (frame.SpotTargets, frame.PointTargets, frame.TintTargets);
        var bytes = cascade * cascade * frame.CascadeLayers * 2 + (long)point.Size * point.Size * point.Layers * 4
            + (long)spot.Size * spot.Size * spot.Layers * 4;
        if (tint.Layers > 0) bytes += 2L * tint.Size * tint.Size * tint.Layers * 4 + FrameBuilder.TintTableWords * 4;
        return bytes;
    }

    private static long MeshBytes(MeshPrimitive primitive, bool expanded)
    {
        var count = primitive.VertexCount;
        var indices = primitive.Indices?.Length ?? count;
        if (primitive.Topology is PrimitiveTopology.TriangleStrip or PrimitiveTopology.TriangleFan) indices = Math.Max(0, indices - 2) * 3;
        // The wireframe view uploads one vertex per triangle corner.
        if (expanded && VertexStreams.Expands(primitive)) count = indices;
        return Math.Max(4, (long)count * VertexBytes) + Math.Max(4, indices * 4L);
    }

    private static long Cached(Dictionary<int, long> cache, int id, GpuResources resources, int max, Func<GpuResources, int, int, long> measure)
    {
        if (!cache.TryGetValue(id, out var bytes)) cache[id] = bytes = measure(resources, id, max);
        return bytes;
    }
}

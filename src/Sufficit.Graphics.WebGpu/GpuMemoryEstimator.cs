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

    internal GpuMemory Estimate(GpuResources? resources, FrameBuilder? frame, SceneLighting lighting, int width, int height, int samples,
        int cascadeSize, long environment)
    {
        if (!ReferenceEquals(resources, _resources)) { _textures.Clear(); _meshes.Clear(); _resources = resources; }
        long textures = 0, meshes = 0, buffers = 2L * Math.Max(4096, FrameBuilder.GlobalWords * 4);
        if (resources is not null)
        {
            for (var i = 0; i < resources.Textures.Count; i++)
                if (!resources.IsTextureReleased(i)) textures += Cached(_textures, i, resources, static (r, id) => TextureFootprint.Bytes(r.Textures[id].Texture.Image.Data.Span, r.Textures[id].Texture.Image.MimeType));
            for (var i = 0; i < resources.Meshes.Count; i++)
                if (!resources.IsMeshReleased(i)) meshes += Cached(_meshes, i, resources, static (r, id) => MeshBytes(r.Meshes[id]));
            for (var i = 0; i < resources.Materials.Count; i++)
                if (!resources.IsMaterialReleased(i)) buffers += resources.Materials[i].Uniform.Length;
            buffers += Math.Max(16, resources.MorphDeltas.Count * 4L);
        }
        if (frame is not null) buffers += (long)frame.SlotCapacity * FrameBuilder.ObjectWords * 4;
        return new GpuMemory(textures, meshes, buffers, RenderTargets(width, height, samples), ShadowMaps(lighting, frame, cascadeSize), environment);
    }

    /// <summary>The specular cube with its roughness mips and the BRDF LUT, both half-float RGBA.</summary>
    internal static long EnvironmentBytes(EnvironmentUpload upload) =>
        6 * TextureFootprint.MipChain(upload.SpecularSize, upload.SpecularSize, upload.Roughness.Length, 8) + (long)upload.LutSize * upload.LutSize * 8;

    /// <summary>The 1x1 placeholders bound when there is no environment.</summary>
    internal const long NoEnvironmentBytes = 6 * 8 + 8;

    // Port of the executors' resize: depth, MSAA colour, HDR, the opaque copy with every mip, the half-size reflection and
    // its depth, and the half-size bloom chain (six levels at most).
    internal static long RenderTargets(int width, int height, int samples)
    {
        if (width <= 0 || height <= 0) return 0;
        long w = width, h = height, s = samples > 1 ? 4 : 1;
        var (rw, rh) = ((w + 1) / 2, (h + 1) / 2);
        var (bw, bh) = (Math.Max(1, w >> 1), Math.Max(1, h >> 1));
        var bloomLevels = Math.Min(6, (int)Math.Floor(Math.Log2(Math.Max(bw, bh))) + 1);
        return w * h * 4 * s + (s > 1 ? w * h * 8 * s : 0) + w * h * 8 + TextureFootprint.MipChain(w, h, 0, 8) + rw * rh * (8 + 4)
            + TextureFootprint.MipChain(bw, bh, bloomLevels, 8);
    }

    // The arrays sized from the packet header (shadowTargets): cascade layers at the renderer's map size in 16 bits, spot and
    // point layers in 32-bit float, plus the tint layers and the buffer the scene shader reads them from.
    internal static long ShadowMaps(SceneLighting lighting, FrameBuilder? frame, int cascadeSize)
    {
        long cascade = Math.Max(16, cascadeSize), point = Math.Max(16, lighting.PointShadowMapSize), spot = Math.Max(16, lighting.SpotShadowMapSize);
        var pointLayers = Math.Max(1, Math.Clamp(lighting.PointShadows, 0, FrameBuilder.MaxPointShadows) * 6);
        var spotLayers = Math.Max(1, Math.Clamp(lighting.SpotShadows, 0, FrameBuilder.MaxSpotShadows));
        var bytes = cascade * cascade * FrameBuilder.MaxCascades * 2 + point * point * pointLayers * 4 + spot * spot * spotLayers * 4;
        if (frame?.TintTargets is { Layers: > 0 } tint) bytes += 2L * tint.Size * tint.Size * tint.Layers * 4 + FrameBuilder.TintTableWords * 4;
        return bytes;
    }

    private static long MeshBytes(MeshPrimitive primitive)
    {
        var count = primitive.VertexCount;
        var indices = primitive.Indices?.Length ?? count;
        if (primitive.Topology is PrimitiveTopology.TriangleStrip or PrimitiveTopology.TriangleFan) indices = Math.Max(0, indices - 2) * 3;
        return Math.Max(4, (long)count * VertexBytes) + Math.Max(4, indices * 4L);
    }

    private static long Cached(Dictionary<int, long> cache, int id, GpuResources resources, Func<GpuResources, int, long> measure)
    {
        if (!cache.TryGetValue(id, out var bytes)) cache[id] = bytes = measure(resources, id);
        return bytes;
    }
}

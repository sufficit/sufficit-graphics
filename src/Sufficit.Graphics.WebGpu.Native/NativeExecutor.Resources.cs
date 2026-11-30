using WebGpuSharp;
using Buffer = WebGpuSharp.Buffer;

namespace Sufficit.Graphics.WebGpu.Native;

internal sealed partial class NativeExecutor
{
    private readonly List<GpuTexture?> _textures = [];
    private readonly List<BindGroup?> _materials = [];
    private readonly List<GpuMesh?> _meshes = [];
    private readonly List<RenderPipeline?> _pipelines = [];
    // The arguments of each scene pipeline, kept to compile it again when the scene's shader features change.
    private readonly List<(bool Blend, bool Cull, string Topology, bool Mask, string? Label, bool Overdraw, uint Features)?> _pipelineArgs = [];
    private uint? _sceneFeatures;
    private readonly Dictionary<TextureFormat, RenderPipeline> _mipPipelines = [];
    private Sampler? _mipSampler;

    /// <summary>
    /// Decodes an encoded image (PNG, JPEG, BMP, TGA, WebP) or transcodes a KTX2 file, uploads it with a full mip chain and
    /// creates its sampler.
    /// </summary>
    /// <remarks><paramref name="width"/> and <paramref name="height"/> (when above 0) are the size C# decided to decode to (TextureSizeLimit).</remarks>
    internal void CreateTexture(int id, ReadOnlySpan<byte> data, string mime, bool srgb, int wrapS, int wrapT, bool nearest, string? label = null,
        int width = 0, int height = 0)
    {
        Texture texture;
        try
        {
            texture = mime == "image/ktx2" ? CreateKtx2(data, srgb) : CreateBitmapTexture(data, srgb, width, height);
        }
        catch (Exception e)
        {
            // One unreadable texture must not stop the scene: it is drawn white and the reason is reported.
            _log.Report(NativeDiagnosticFacts.Texture(id, mime, e));
            texture = Upload(1, 1, [255, 255, 255, 255], srgb);
        }
        if (label is not null) texture.SetLabel(label);
        var filter = nearest ? FilterMode.Nearest : FilterMode.Linear;
        var descriptor = new SamplerDescriptor
        {
            AddressModeU = GpuEnums.WrapOf(wrapS), AddressModeV = GpuEnums.WrapOf(wrapT), MagFilter = filter, MinFilter = filter,
            MipmapFilter = MipmapFilterMode.Linear, MaxAnisotropy = (ushort)(nearest ? 1 : 8)
        };
        Put(_textures, id, new GpuTexture(texture, texture.CreateView(), _device.CreateSampler(ref descriptor)!));
    }

    private Texture CreateBitmapTexture(ReadOnlySpan<byte> data, bool srgb, int targetWidth = 0, int targetHeight = 0)
    {
        var (width, height, rgba) = TextureDecoder.Decode(data);
        // Halved with a box filter until it has the size C# asked for (the browser resizes while decoding).
        while (targetWidth > 0 && targetHeight > 0 && (width > targetWidth || height > targetHeight))
            (width, height, rgba) = ImageHalving.Halve(width, height, rgba);
        return Upload((uint)width, (uint)height, rgba, srgb);
    }

    // RGBA8 base level, then the mip chain on the GPU.
    private Texture Upload(uint width, uint height, byte[] rgba, bool srgb)
    {
        var levels = (uint)Math.Floor(Math.Log2(Math.Max(width, height))) + 1;
        var format = srgb ? TextureFormat.RGBA8UnormSrgb : TextureFormat.RGBA8Unorm;
        var texture = CreateTexture(width, height, 1, format, TextureUsage.TextureBinding | TextureUsage.CopyDst | TextureUsage.RenderAttachment, levels);
        _queue.WriteTexture(new TexelCopyTextureInfo { Texture = texture }, rgba, new TexelCopyBufferLayout { BytesPerRow = width * 4, RowsPerImage = height },
            new Extent3D(width, height, 1));
        Mipmaps(texture, format, levels);
        return texture;
    }

    // Box-filters each level from the previous one with the C# mipmap shader (one pass per level and layer).
    private void Mipmaps(Texture texture, TextureFormat format, uint levels, uint layers = 1)
    {
        if (!_mipPipelines.TryGetValue(format, out var pipeline))
            _mipPipelines[format] = pipeline = _device.CreateRenderPipelineSync(new RenderPipelineDescriptor
            {
                Layout = null,
                Vertex = new() { Module = _mipModule, EntryPoint = "vs" },
                Fragment = new FragmentState { Module = _mipModule, EntryPoint = "fs", Targets = [new() { Format = format }] }
            });
        _mipSampler ??= CreateSampler(FilterMode.Linear, AddressMode.ClampToEdge, AddressMode.ClampToEdge, mipmaps: false);
        var encoder = _device.CreateCommandEncoder();
        for (uint layer = 0; layer < layers; layer++)
            for (uint level = 1; level < levels; level++)
            {
                var group = _device.CreateBindGroup(new BindGroupDescriptor
                {
                    Layout = pipeline.GetBindGroupLayout(0), Entries = [Entry(0, Level(texture, level - 1, layer)), Entry(1, _mipSampler)]
                });
                var pass = encoder.BeginRenderPass(new RenderPassDescriptor
                {
                    ColorAttachments = [new() { View = Level(texture, level, layer), LoadOp = LoadOp.Clear, StoreOp = StoreOp.Store, ClearValue = Transparent }]
                });
                pass.SetPipeline(pipeline);
                pass.SetBindGroup(0, group);
                pass.Draw(3);
                pass.End();
            }
        _queue.Submit(encoder.Finish());
    }

    /// <summary>
    /// Material uniform plus ten texture slots: base, metal-rough, normal, occlusion, emissive, then five extension units
    /// with their own samplers (C# assigns the extension maps); -1 uses a default.
    /// </summary>
    internal void CreateMaterial(int id, ReadOnlySpan<byte> uniform, IReadOnlyList<int> textureIds, string? label = null)
    {
        var buffer = CreateBuffer((ulong)uniform.Length, BufferUsage.Uniform | BufferUsage.CopyDst);
        if (label is not null) buffer.SetLabel(label);
        _queue.WriteBuffer(buffer, 0, uniform);
        TextureView View(int slot) => textureIds[slot] >= 0 && _textures[textureIds[slot]] is { } t ? t.View : slot == 2 ? _flatNormal : _white;
        Sampler Sampler(int slot) => textureIds[slot] >= 0 && _textures[textureIds[slot]] is { } t ? t.Sampler : _defaultSampler;
        var sampler = Sampler(0);
        Put(_materials, id, _device.CreateBindGroup(new BindGroupDescriptor
        {
            Label = label ?? default(WGPURefText),
            Layout = _layout1,
            Entries = [Entry(0, buffer), Entry(1, sampler), Entry(2, View(0)), Entry(3, View(1)), Entry(4, View(2)), Entry(5, View(3)), Entry(6, View(4)),
                Entry(7, View(5)), Entry(8, View(6)), Entry(9, View(7)), Entry(10, View(8)), Entry(11, View(9)),
                Entry(12, Sampler(5)), Entry(13, Sampler(6)), Entry(14, Sampler(7)), Entry(15, Sampler(8)), Entry(16, Sampler(9))]
        }));
    }

    /// <summary>Seven vertex streams and a uint32 index buffer (see <see cref="VertexStreams"/>).</summary>
    internal void CreateMesh(int id, IReadOnlyList<byte[]> streams, byte[] indices, int indexCount, string? label = null)
    {
        Buffer Upload(byte[] data, BufferUsage usage)
        {
            var buffer = CreateBuffer((ulong)Math.Max(4, (data.Length + 3) & ~3), usage | BufferUsage.CopyDst);
            if (label is not null) buffer.SetLabel(label);
            var length = data.Length & ~3;
            if (length > 0) _queue.WriteBuffer(buffer, 0, data.AsSpan(0, length));
            return buffer;
        }
        var vertex = new Buffer[streams.Count];
        for (var i = 0; i < streams.Count; i++) vertex[i] = Upload(streams[i], BufferUsage.Vertex);
        Put(_meshes, id, new GpuMesh(vertex, Upload(indices, BufferUsage.Index), (uint)indexCount));
    }

    /// <summary>Replaces the morph delta buffer (vec4 rows, see <see cref="GpuResources.MorphDeltas"/>).</summary>
    internal void CreateMorph(ReadOnlySpan<byte> data)
    {
        _morphBuffer.Destroy();
        _morphBuffer = CreateBuffer((ulong)Math.Max(16, data.Length), BufferUsage.Storage | BufferUsage.CopyDst);
        if (data.Length > 0) _queue.WriteBuffer(_morphBuffer, 0, data);
        _bindGroup0 = null;
    }

    /// <summary>Main and mirror pipelines for one C# pipeline key.</summary>
    /// <remarks><paramref name="overdraw"/>: the Overdraw debug view (C# recreates every pipeline with it): add one per shaded fragment, no depth test.
    /// <paramref name="features"/>: the material's shader features (ShaderFeatures); the main pipeline is compiled once the
    /// first packet gives the scene's (header word 41), and again whenever they change. Mirror pipelines keep every feature.</remarks>
    internal void CreatePipeline(int id, bool blend, bool cull, string topology, bool mask, string? label = null, bool overdraw = false,
        uint features = uint.MaxValue)
    {
        CreateReflectionPipeline(id, blend, cull, topology);
        while (_pipelineArgs.Count <= id) _pipelineArgs.Add(null);
        _pipelineArgs[id] = (blend, cull, topology, mask, label, overdraw, features);
        if (_sceneFeatures is { } scene) BuildPipeline(id, scene);
    }

    // Compiles every scene pipeline again when the scene's shader features change (lights added, shadows or a debug view
    // turned on): rare, and never per frame.
    private void SceneFeatures(uint scene)
    {
        if (_sceneFeatures == scene) return;
        _sceneFeatures = scene;
        for (var id = 0; id < _pipelineArgs.Count; id++)
            if (_pipelineArgs[id] is not null) BuildPipeline(id, scene);
    }

    private void BuildPipeline(int id, uint scene)
    {
        var (blend, cull, topology, mask, label, overdraw, features) = _pipelineArgs[id]!.Value;
        // Alpha-to-coverage needs MSAA: the executor knows its sample count, C# only flags masked materials.
        var coverage = mask && _samples > 1;
        Put(_pipelines, id, _device.CreateRenderPipelineSync(new RenderPipelineDescriptor
        {
            Label = label ?? default(WGPURefText),
            Layout = _pipelineLayout,
            Vertex = new() { Module = _module, EntryPoint = "vs", Buffers = VertexLayout() },
            Fragment = new FragmentState
            {
                Module = _module, EntryPoint = "fs",
                Constants = [new ConstantEntry("alphaToCoverage", coverage ? 1 : 0), new ConstantEntry("features", features | scene)],
                Targets = [new() { Format = Hdr, Blend = overdraw ? AddBlend : blend ? AlphaBlend : null }]
            },
            Primitive = Primitive(topology, cull, FrontFace.CCW),
            DepthStencil = new DepthStencilState
            {
                Format = _depthFormat, DepthWriteEnabled = blend || overdraw ? OptionalBool.False : OptionalBool.True,
                DepthCompare = overdraw ? CompareFunction.Always : _depthCompare
            },
            Multisample = new() { Count = (uint)_samples, AlphaToCoverageEnabled = coverage }
        }));
    }

    private static BlendState AlphaBlend => new()
    {
        Color = new() { SrcFactor = BlendFactor.SrcAlpha, DstFactor = BlendFactor.OneMinusSrcAlpha },
        Alpha = new() { SrcFactor = BlendFactor.One, DstFactor = BlendFactor.OneMinusSrcAlpha }
    };

    private static BlendState AddBlend => new()
    {
        Color = new() { SrcFactor = BlendFactor.One, DstFactor = BlendFactor.One },
        Alpha = new() { SrcFactor = BlendFactor.One, DstFactor = BlendFactor.One }
    };

    private static PrimitiveState Primitive(string topology, bool cull, FrontFace front)
    {
        var mapped = GpuEnums.TopologyOf(topology);
        return new()
        {
            Topology = mapped, FrontFace = front,
            CullMode = cull && mapped == WebGpuSharp.PrimitiveTopology.TriangleList ? CullMode.Back : CullMode.None,
            StripIndexFormat = mapped == WebGpuSharp.PrimitiveTopology.LineStrip ? IndexFormat.Uint32 : IndexFormat.Undefined
        };
    }

    /// <summary>Releases the scene's meshes and textures (a new scene follows).</summary>
    internal void Clear()
    {
        foreach (var mesh in _meshes)
        {
            if (mesh is null) continue;
            foreach (var buffer in mesh.Vertex) buffer.Destroy();
            mesh.Index.Destroy();
        }
        foreach (var texture in _textures) texture?.Texture.Destroy();
        _textures.Clear(); _materials.Clear(); _meshes.Clear(); _pipelines.Clear(); _pipelineArgs.Clear(); _reflectionPipelines.Clear();
    }
}

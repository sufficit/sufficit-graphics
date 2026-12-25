using WebGpuSharp;
using Buffer = WebGpuSharp.Buffer;

namespace Sufficit.Graphics.WebGpu.Native;

/// <summary>
/// Native counterpart of <c>sufficit-graphics-webgpu.js</c>: creates GPU objects by id and replays the frame packet
/// built by <see cref="FrameBuilder"/>. It decides nothing; every layout constant is read from the packet header, and
/// the structure follows the JavaScript executor function by function so both backends replay identical packets.
/// </summary>
internal sealed partial class NativeExecutor : IDisposable
{
    internal const TextureFormat Hdr = TextureFormat.RGBA16Float;

    /// <summary>Format of the offscreen output (the output pass already writes display-encoded values).</summary>
    internal const TextureFormat OutputFormat = TextureFormat.RGBA8Unorm;

    private readonly Device _device;
    private readonly Queue _queue;
    private readonly int _samples;
    private readonly uint _shadowSize;
    private readonly TextureFormat _depthFormat;
    private readonly CompareFunction _depthCompare;
    private readonly ShaderModule _module, _mipModule, _outputModule;
    private readonly BindGroupLayout _layout0, _layout1, _layout2, _layout2Tint;
    private readonly PipelineLayout _pipelineLayout, _shadowPipelineLayout;
    private readonly RenderPipeline _outputPipeline;
    private readonly TextureFormat _cascadeFormat, _localFormat;
    private readonly RenderPipeline[] _cascadePipelines, _localPipelines;
    private readonly TextureFormat _tintFormat;
    private readonly RenderPipeline _tintPipeline;
    private readonly Sampler _envSampler, _shadowSampler, _defaultSampler;
    private readonly Texture _shadowStandIn;
    private readonly TextureView _white, _flatNormal;
    private readonly DiagnosticLog _log;
    // The WGSL modules by name (NativeRenderer.ReloadShaders replaces them by creating another executor).
    private readonly IReadOnlyDictionary<string, string> _shaders;
    private Buffer _globalsBuffer, _morphBuffer;
    private Texture _envCube, _envLut;
    private Texture? _shadowMap, _pointShadowMap, _spotShadowMap;
    private Texture? _tintMap;
    private Buffer _tintBuffer;
    private bool _tintActive;
    private int _shadowPassCapacity;
    private Buffer? _objectBuffer, _jointBuffer, _weightBuffer, _instanceBuffer, _shadowPassBuffer, _localLightBuffer, _clusterBuffer;
    private BindGroup? _bindGroup0, _bindGroup0Shadow, _bindGroup0Reflection, _shadowPassGroup, _tintPassGroup;
    private BindGroup[]? _outputGroup;
    // Dynamic resolution: the output pipeline that scales the scene up (compiled on first use), and the pipeline the output groups belong to.
    private RenderPipeline? _outputGroupPipeline;
    private readonly Dictionary<(bool Scaled, uint Skips), RenderPipeline> _outputVariants = [];
    // A new executor (first load or after a lost device) has no object slots: its first packet must carry all of them.
    private bool _needFull = true;

    /// <param name="device">The device.</param>
    /// <param name="sampleCount">MSAA samples (1 or 4).</param>
    /// <param name="shadowMapSize">Cascade shadow map size.</param>
    /// <param name="log">Where compiler messages and errors go.</param>
    /// <param name="shaders">Every WGSL module by name (WgslSources.Resolve); null uses the built-in sources.</param>
    internal NativeExecutor(Device device, int sampleCount, int shadowMapSize, DiagnosticLog log, IReadOnlyDictionary<string, string>? shaders = null)
    {
        _shaders = shaders ?? WgslSources.Resolve(null, sampleCount);
        (_device, _queue, _log) = (device, device.GetQueue(), log);
        _samples = sampleCount == 1 ? 1 : 4;
        _shadowSize = (uint)Math.Max(16, shadowMapSize);
        (_depthFormat, _depthCompare) = (GpuEnums.TextureFormatOf(FrameBuilder.DepthFormat), GpuEnums.CompareOf(FrameBuilder.DepthCompare));
        _module = Compile("scene", _shaders["scene"]);
        _mipModule = Compile("mipmap", _shaders["mipmap"]);
        _globalsBuffer = CreateBuffer(4096, BufferUsage.Uniform | BufferUsage.CopyDst);
        _layout0 = device.CreateBindGroupLayout(new BindGroupLayoutDescriptor
        {
            Entries = [
                UniformEntry(0, ShaderStage.Vertex | ShaderStage.Fragment),
                StorageEntry(1), StorageEntry(2), StorageEntry(3), StorageEntry(4),
                TextureEntry(5, TextureSampleType.Depth, TextureViewDimension.D2Array),
                SamplerEntry(6, SamplerBindingType.Comparison),
                TextureEntry(7, TextureSampleType.Float, TextureViewDimension.Cube),
                SamplerEntry(8, SamplerBindingType.Filtering),
                TextureEntry(9, TextureSampleType.Float, TextureViewDimension.D2), StorageEntry(10),
                TextureEntry(11, TextureSampleType.Float, TextureViewDimension.D2),
                TextureEntry(12, TextureSampleType.Depth, TextureViewDimension.D2Array),
                TextureEntry(13, TextureSampleType.Depth, TextureViewDimension.D2Array),
                // Local lights and their clusters (C# builds both; see LightClusters).
                FragmentStorageEntry(14), FragmentStorageEntry(15),
                // Transmissive shadows: the tint table and layers (see TintPass).
                FragmentStorageEntry(16),
                // GPU-culled instance sets: their entries and the instances' world matrices (see CullPass).
                StorageEntry(17), StorageEntry(18)]
        });
        _envSampler = CreateSampler(FilterMode.Linear, AddressMode.ClampToEdge, AddressMode.ClampToEdge);
        _envCube = CreateTexture(1, 1, 6, Hdr, TextureUsage.TextureBinding);
        _envLut = CreateTexture(1, 1, 1, Hdr, TextureUsage.TextureBinding);
        _fogStandIn = CreateTexture(1, 1, 1, Hdr, TextureUsage.TextureBinding);
        _outputModule = Compile("output", _shaders["output"]);
        _outputPipeline = device.CreateRenderPipelineSync(new RenderPipelineDescriptor
        {
            Layout = null,
            Vertex = new() { Module = _outputModule, EntryPoint = "vsOutput" },
            Fragment = new FragmentState { Module = _outputModule, EntryPoint = "fsOutput", Targets = [new() { Format = OutputFormat }] }
        });
        // The shadow pass cannot sample the map it renders into: it binds a 1x1 stand-in instead.
        _shadowStandIn = CreateTexture(1, 1, 1, TextureFormat.Depth16Unorm, TextureUsage.RenderAttachment | TextureUsage.TextureBinding);
        var shadowSampler = new SamplerDescriptor { Compare = CompareFunction.Less, MagFilter = FilterMode.Linear, MinFilter = FilterMode.Linear };
        _shadowSampler = device.CreateSampler(ref shadowSampler)!;
        _morphBuffer = CreateBuffer(16, BufferUsage.Storage | BufferUsage.CopyDst);
        InitCulling();
        _layout1 = device.CreateBindGroupLayout(new BindGroupLayoutDescriptor
        {
            Entries = [
                UniformEntry(0, ShaderStage.Fragment), SamplerEntry(1, SamplerBindingType.Filtering),
                TextureEntry(2, TextureSampleType.Float, TextureViewDimension.D2), TextureEntry(3, TextureSampleType.Float, TextureViewDimension.D2),
                TextureEntry(4, TextureSampleType.Float, TextureViewDimension.D2), TextureEntry(5, TextureSampleType.Float, TextureViewDimension.D2),
                TextureEntry(6, TextureSampleType.Float, TextureViewDimension.D2),
                // Extension texture units and their samplers (C# assigns the material's extension maps to them).
                TextureEntry(7, TextureSampleType.Float, TextureViewDimension.D2), TextureEntry(8, TextureSampleType.Float, TextureViewDimension.D2),
                TextureEntry(9, TextureSampleType.Float, TextureViewDimension.D2), TextureEntry(10, TextureSampleType.Float, TextureViewDimension.D2),
                TextureEntry(11, TextureSampleType.Float, TextureViewDimension.D2),
                SamplerEntry(12, SamplerBindingType.Filtering), SamplerEntry(13, SamplerBindingType.Filtering), SamplerEntry(14, SamplerBindingType.Filtering),
                SamplerEntry(15, SamplerBindingType.Filtering), SamplerEntry(16, SamplerBindingType.Filtering)]
        });
        _pipelineLayout = device.CreatePipelineLayout(new PipelineLayoutDescriptor { BindGroupLayouts = [_layout0, _layout1] });
        // Shadow passes share the globals; each pass reads its light projection at a dynamic offset in group 2.
        _layout2 = device.CreateBindGroupLayout(new BindGroupLayoutDescriptor
        {
            Entries = [new BindGroupLayoutEntry
            {
                Binding = 0, Visibility = ShaderStage.Vertex,
                Buffer = new BufferBindingLayout { Type = BufferBindingType.Uniform, HasDynamicOffset = true, MinBindingSize = 64 }
            }]
        });
        _shadowPipelineLayout = device.CreatePipelineLayout(new PipelineLayoutDescriptor { BindGroupLayouts = [_layout0, _layout1, _layout2] });
        // Tint passes also read their packet entry (opaque map and layer), in the second half of the pass buffer.
        _layout2Tint = device.CreateBindGroupLayout(new BindGroupLayoutDescriptor
        {
            Entries = [
                new BindGroupLayoutEntry
                {
                    Binding = 0, Visibility = ShaderStage.Vertex,
                    Buffer = new BufferBindingLayout { Type = BufferBindingType.Uniform, HasDynamicOffset = true, MinBindingSize = 64 }
                },
                new BindGroupLayoutEntry
                {
                    Binding = 1, Visibility = ShaderStage.Fragment,
                    Buffer = new BufferBindingLayout { Type = BufferBindingType.Uniform, HasDynamicOffset = true, MinBindingSize = 16 }
                }]
        });
        _white = Solid(255, 255, 255, 255);
        _flatNormal = Solid(128, 128, 255, 255);
        _defaultSampler = CreateSampler(FilterMode.Linear, AddressMode.Repeat, AddressMode.Repeat);
        InitWater();
        InitBloom();
        InitOcclusion();
        // Shadow map formats decided by C#: cascades and local (spot and point) lights; one solid and one masked pipeline each.
        (_cascadeFormat, _localFormat) = (GpuEnums.TextureFormatOf(FrameBuilder.CascadeShadowFormat), GpuEnums.TextureFormatOf(FrameBuilder.LocalShadowFormat));
        _cascadePipelines = [ShadowPipeline("vsShadow", null, _cascadeFormat), ShadowPipeline("vsShadowMasked", "fsShadowMasked", _cascadeFormat)];
        _localPipelines = _localFormat == _cascadeFormat ? _cascadePipelines
            : [ShadowPipeline("vsShadow", null, _localFormat), ShadowPipeline("vsShadowMasked", "fsShadowMasked", _localFormat)];
        // Transmissive casters multiply the light they let through into a colour layer cleared to white.
        _tintFormat = GpuEnums.TextureFormatOf(FrameBuilder.TintShadowFormat);
        _tintPipeline = TintPipeline();
        _tintBuffer = CreateBuffer(256, BufferUsage.Storage | BufferUsage.CopyDst);
        InitTiming();
    }

    /// <summary>Draw calls of the last frame (main, shadow, mirror and water).</summary>
    internal int Draws { get; private set; }

    /// <summary>The executor lost its object slots (a new buffer): the next packet must carry all of them.</summary>
    internal bool NeedFull => _needFull;

    /// <summary>The next packet must carry everything (as after a failed frame, which may have skipped object updates or shadow passes).</summary>
    internal void RequestFull() => _needFull = true;

    private RenderPipeline ShadowPipeline(string vertex, string? fragment, TextureFormat format) => _device.CreateRenderPipelineSync(new RenderPipelineDescriptor
    {
        Layout = _shadowPipelineLayout,
        Vertex = new() { Module = _module, EntryPoint = vertex, Buffers = VertexLayout() },
        Fragment = fragment is null ? null : new FragmentState { Module = _module, EntryPoint = fragment, Targets = [] },
        Primitive = new() { Topology = WebGpuSharp.PrimitiveTopology.TriangleList, CullMode = CullMode.None },
        DepthStencil = new DepthStencilState { Format = format, DepthWriteEnabled = OptionalBool.True, DepthCompare = CompareFunction.Less }
    });

    private ShaderModule Compile(string name, string code)
    {
        var module = _device.CreateShaderModuleWGSL(new ShaderModuleWGSLDescriptor { Code = code });
        var log = _log;
        module.GetCompilationInfoSync((_, info) =>
        {
            foreach (var message in info) log.Report(NativeDiagnosticFacts.Shader(name, message.Type, message.LineNum, message.LinePos,
                System.Text.Encoding.UTF8.GetString(message.Message)));
        });
        return module;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        // The device belongs to the renderer; the executor releases what it created for the scene and the frame.
        Clear();
        _target?.Destroy();
        _target = null;
        ReleaseOcclusion();
        _occlusionStandIn.Destroy();
        ReleaseFog();
        _fogStandIn.Destroy();
        foreach (var texture in new[] { _envCube, _envLut, _shadowMap, _pointShadowMap, _spotShadowMap, _shadowStandIn, _tintMap }) texture?.Destroy();
        foreach (var buffer in new[] { _globalsBuffer, _morphBuffer, _objectBuffer, _jointBuffer, _weightBuffer, _instanceBuffer, _shadowPassBuffer, _reflectionGlobals,
            _localLightBuffer, _clusterBuffer, _tintBuffer, _resolveBuffer })
            buffer?.Destroy();
        ReleaseTimingReadbacks();
        _querySet?.Destroy();
    }
}

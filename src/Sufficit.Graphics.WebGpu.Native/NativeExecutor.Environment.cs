using WebGpuSharp;
using Buffer = WebGpuSharp.Buffer;

namespace Sufficit.Graphics.WebGpu.Native;

internal sealed partial class NativeExecutor
{
    private RenderPipeline? _equirectPipeline, _prefilterPipeline;

    /// <summary>
    /// Builds the image-based lighting from C#-prepared data, running the C#-provided WGSL: equirectangular source to a
    /// base cube (mipmapped), GGX prefilter per mip and face, BRDF LUT upload.
    /// </summary>
    internal void CreateEnvironment(EnvironmentUpload upload)
    {
        var usage = TextureUsage.TextureBinding | TextureUsage.RenderAttachment | TextureUsage.CopyDst;
        var (width, height, baseSize, specularSize) = ((uint)upload.Width, (uint)upload.Height, (uint)upload.BaseSize, (uint)upload.SpecularSize);
        var source = CreateTexture(width, height, 1, Hdr, usage);
        _queue.WriteTexture(new TexelCopyTextureInfo { Texture = source }, upload.Equirect, new TexelCopyBufferLayout { BytesPerRow = width * 8, RowsPerImage = height },
            new Extent3D(width, height, 1));
        var baseLevels = (uint)Math.Floor(Math.Log2(baseSize)) + 1;
        var cube = CreateTexture(baseSize, baseSize, 6, Hdr, usage, baseLevels);
        var specular = CreateTexture(specularSize, specularSize, 6, Hdr, usage, (uint)upload.Roughness.Length);
        var sampler = CreateSampler(FilterMode.Linear, AddressMode.Repeat, AddressMode.ClampToEdge);
        RenderPipeline Pipeline(string code, string name)
        {
            var module = Compile(name, code);
            return _device.CreateRenderPipelineSync(new RenderPipelineDescriptor
            {
                Layout = null,
                Vertex = new() { Module = module, EntryPoint = "vs" },
                Fragment = new FragmentState { Module = module, EntryPoint = "fs", Targets = [new() { Format = Hdr }] }
            });
        }
        // Compiled once per executor: a procedural sky (C27) builds its environment again as the sun moves.
        var equirect = _equirectPipeline ??= Pipeline(_shaders["equirect"], "equirect");
        var prefilter = _prefilterPipeline ??= Pipeline(_shaders["prefilter"], "prefilter");
        var buffers = new List<Buffer>();
        void Run(CommandEncoder encoder, RenderPipeline pipeline, TextureView target, float a, float b, float c, float d, TextureView sourceView)
        {
            var uniform = CreateBuffer(16, BufferUsage.Uniform | BufferUsage.CopyDst);
            _queue.WriteBuffer(uniform, 0, (ReadOnlySpan<float>)[a, b, c, d]);
            buffers.Add(uniform);
            var group = _device.CreateBindGroup(new BindGroupDescriptor
            {
                Layout = pipeline.GetBindGroupLayout(0), Entries = [Entry(0, uniform), Entry(1, sourceView), Entry(2, sampler)]
            });
            var pass = encoder.BeginRenderPass(new RenderPassDescriptor
            {
                ColorAttachments = [new() { View = target, LoadOp = LoadOp.Clear, StoreOp = StoreOp.Store, ClearValue = Transparent }]
            });
            pass.SetPipeline(pipeline);
            pass.SetBindGroup(0, group);
            pass.Draw(3);
            pass.End();
        }
        var encoder = _device.CreateCommandEncoder();
        for (uint face = 0; face < 6; face++) Run(encoder, equirect, Level(cube, 0, face), face, 0, baseSize, 0, source.CreateView());
        _queue.Submit(encoder.Finish());
        Mipmaps(cube, Hdr, baseLevels, 6);
        encoder = _device.CreateCommandEncoder();
        var cubeView = ViewOf(cube, TextureViewDimension.Cube);
        for (var level = 0; level < upload.Roughness.Length; level++)
            for (uint face = 0; face < 6; face++)
                Run(encoder, prefilter, Level(specular, (uint)level, face), face, upload.Roughness[level], baseSize, upload.Samples, cubeView);
        _queue.Submit(encoder.Finish());
        var lutSize = (uint)upload.LutSize;
        var lut = CreateTexture(lutSize, lutSize, 1, Hdr, TextureUsage.TextureBinding | TextureUsage.CopyDst);
        _queue.WriteTexture(new TexelCopyTextureInfo { Texture = lut }, upload.Lut, new TexelCopyBufferLayout { BytesPerRow = lutSize * 8, RowsPerImage = lutSize },
            new Extent3D(lutSize, lutSize, 1));
        _queue.OnSubmittedWorkSync();
        source.Destroy();
        cube.Destroy();
        foreach (var buffer in buffers) buffer.Destroy();
        _envCube.Destroy();
        _envLut.Destroy();
        (_envCube, _envLut) = (specular, lut);
        (_bindGroup0, _outputGroup) = (null, null);
    }

    /// <summary>Disables the image-based lighting (1x1 placeholders keep the bind groups valid).</summary>
    internal void ClearEnvironment()
    {
        _envCube.Destroy();
        _envLut.Destroy();
        _envCube = CreateTexture(1, 1, 6, Hdr, TextureUsage.TextureBinding);
        _envLut = CreateTexture(1, 1, 1, Hdr, TextureUsage.TextureBinding);
        (_bindGroup0, _outputGroup) = (null, null);
    }
}

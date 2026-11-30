using WebGpuSharp;
using Buffer = WebGpuSharp.Buffer;

namespace Sufficit.Graphics.WebGpu.Native;

// Bloom: the executor only chains the passes; C# owns the shaders, intensity and threshold (globals) and the mip count.
internal sealed partial class NativeExecutor
{
    private const uint BloomLevels = 6;
    private readonly List<Buffer> _frameBuffers = [];
    private RenderPipeline _bloomDown = null!, _bloomUp = null!;
    private Sampler _bloomSampler = null!;

    private void InitBloom()
    {
        var module = Compile("bloom", _shaders["bloom"]);
        RenderPipeline Pipeline(string entryPoint, bool additive) => _device.CreateRenderPipelineSync(new RenderPipelineDescriptor
        {
            Layout = null,
            Vertex = new() { Module = module, EntryPoint = "vsBloom" },
            Fragment = new FragmentState
            {
                Module = module, EntryPoint = entryPoint,
                Targets = [new()
                {
                    Format = Hdr,
                    Blend = additive ? new BlendState
                    {
                        Color = new() { SrcFactor = BlendFactor.One, DstFactor = BlendFactor.One },
                        Alpha = new() { SrcFactor = BlendFactor.One, DstFactor = BlendFactor.One }
                    } : null
                }]
            }
        });
        _bloomDown = Pipeline("fsBloomDown", false);
        _bloomUp = Pipeline("fsBloomUp", true);
        _bloomSampler = CreateSampler(FilterMode.Linear, AddressMode.ClampToEdge, AddressMode.ClampToEdge, mipmaps: false);
    }

    // Six levels, fewer when the half-resolution target is too small for them (under 64 pixels wide and high).
    private static uint BloomChain(uint width, uint height) => Math.Min(BloomLevels, (uint)Math.Floor(Math.Log2(Math.Max(width, height))) + 1);

    private void BloomPasses(CommandEncoder encoder, int mips)
    {
        if (mips == 0) return;
        var target = _target!;
        var bloom = target.Bloom;
        var levels = (uint)Math.Min(mips, (int)bloom.GetMipLevelCount());
        void Run(RenderPipeline pipeline, TextureView source, uint sourceWidth, uint sourceHeight, TextureView destination, bool first, bool load)
        {
            var parameters = CreateBuffer(16, BufferUsage.Uniform | BufferUsage.CopyDst);
            _queue.WriteBuffer(parameters, 0, (ReadOnlySpan<float>)[1f / sourceWidth, 1f / sourceHeight, first ? 1 : 0, 0]);
            var pass = BeginPass(encoder, RenderPassKind.Bloom, new RenderPassDescriptor
            {
                ColorAttachments = [new() { View = destination, LoadOp = load ? LoadOp.Load : LoadOp.Clear, StoreOp = StoreOp.Store, ClearValue = Transparent }]
            });
            pass.SetPipeline(pipeline);
            pass.SetBindGroup(0, _device.CreateBindGroup(new BindGroupDescriptor { Layout = pipeline.GetBindGroupLayout(0), Entries = [Entry(0, _globalsBuffer)] }));
            pass.SetBindGroup(1, _device.CreateBindGroup(new BindGroupDescriptor
            {
                Layout = pipeline.GetBindGroupLayout(1), Entries = [Entry(0, source), Entry(1, _bloomSampler), Entry(2, parameters)]
            }));
            pass.Draw(3);
            pass.End();
            _frameBuffers.Add(parameters);
        }
        uint Width(uint i) => Math.Max(1, bloom.GetWidth() >> (int)i);
        uint Height(uint i) => Math.Max(1, bloom.GetHeight() >> (int)i);
        Run(_bloomDown, target.Hdr.CreateView(), target.Width, target.Height, Level(bloom, 0, 0), true, false);
        for (uint i = 1; i < levels; i++) Run(_bloomDown, Level(bloom, i - 1, 0), Width(i - 1), Height(i - 1), Level(bloom, i, 0), false, false);
        for (var i = levels - 1; i > 0; i--) Run(_bloomUp, Level(bloom, i, 0), Width(i), Height(i), Level(bloom, i - 1, 0), false, true);
    }
}

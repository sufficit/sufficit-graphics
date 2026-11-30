using WebGpuSharp;
using Buffer = WebGpuSharp.Buffer;

namespace Sufficit.Graphics.WebGpu.Native;

internal sealed partial class NativeExecutor
{
    /// <summary>
    /// Copies the display-encoded output into a window's surface texture, pixel for pixel. Surfaces come in the formats the
    /// platform offers (usually BGRA8), while the output pass renders RGBA8, so presentation is a draw rather than a copy.
    /// </summary>
    internal const string PresentWgsl = """
        @group(0) @binding(0) var source: texture_2d<f32>;

        @vertex
        fn vsPresent(@builtin(vertex_index) index: u32) -> @builtin(position) vec4f {
            let uv = vec2f(f32((index << 1u) & 2u), f32(index & 2u));
            return vec4f(uv * 2.0 - 1.0, 0.0, 1.0);
        }

        @fragment
        fn fsPresent(@builtin(position) position: vec4f) -> @location(0) vec4f {
            return vec4f(textureLoad(source, vec2i(position.xy), 0).rgb, 1.0);
        }
        """;

    private ShaderModule? _presentModule;
    private RenderPipeline? _presentPipeline;
    private TextureFormat _presentFormat;
    private BindGroup? _presentGroup;
    private Texture? _presentSource;

    /// <summary>
    /// Draws the output of the last <see cref="Execute"/> into <paramref name="surface"/> (same size as the target) and
    /// releases the frame's transient buffers without waiting for the GPU.
    /// </summary>
    internal void Present(TextureView surface, TextureFormat format)
    {
        var target = _target ?? throw new InvalidOperationException("Nothing was rendered yet.");
        if (_presentPipeline is null || _presentFormat != format)
        {
            _presentModule ??= Compile("present", PresentWgsl);
            _presentPipeline = _device.CreateRenderPipelineSync(new RenderPipelineDescriptor
            {
                Layout = null,
                Vertex = new() { Module = _presentModule, EntryPoint = "vsPresent" },
                Fragment = new FragmentState { Module = _presentModule, EntryPoint = "fsPresent", Targets = [new() { Format = format }] }
            });
            (_presentFormat, _presentGroup) = (format, null);
        }
        if (_presentGroup is null || !ReferenceEquals(_presentSource, target.Output))
        {
            _presentGroup = _device.CreateBindGroup(new BindGroupDescriptor
            {
                Layout = _presentPipeline.GetBindGroupLayout(0), Entries = [Entry(0, target.Output.CreateView())]
            });
            _presentSource = target.Output;
        }
        var encoder = _device.CreateCommandEncoder();
        var pass = encoder.BeginRenderPass(new RenderPassDescriptor
        {
            ColorAttachments = [new() { View = surface, LoadOp = LoadOp.Clear, StoreOp = StoreOp.Store, ClearValue = Transparent }]
        });
        pass.SetPipeline(_presentPipeline);
        pass.SetBindGroup(0, _presentGroup);
        pass.Draw(3);
        pass.End();
        _queue.Submit(encoder.Finish());
        // Destroying a buffer that submitted work still uses is deferred by WebGPU until that work completes.
        foreach (Buffer buffer in _frameBuffers) buffer.Destroy();
        _frameBuffers.Clear();
    }
}

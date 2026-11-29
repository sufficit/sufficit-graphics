using WebGpuSharp;
using Buffer = WebGpuSharp.Buffer;

namespace Sufficit.Graphics.WebGpu.Native;

internal sealed partial class NativeExecutor
{
    private static BindGroupLayoutEntry UniformEntry(uint binding, ShaderStage visibility) =>
        new() { Binding = binding, Visibility = visibility, Buffer = new BufferBindingLayout { Type = BufferBindingType.Uniform } };

    private static BindGroupLayoutEntry StorageEntry(uint binding) =>
        new() { Binding = binding, Visibility = ShaderStage.Vertex, Buffer = new BufferBindingLayout { Type = BufferBindingType.ReadOnlyStorage } };

    private static BindGroupLayoutEntry FragmentStorageEntry(uint binding) =>
        new() { Binding = binding, Visibility = ShaderStage.Fragment, Buffer = new BufferBindingLayout { Type = BufferBindingType.ReadOnlyStorage } };

    private static BindGroupLayoutEntry TextureEntry(uint binding, TextureSampleType type, TextureViewDimension dimension, bool multisampled = false) =>
        new()
        {
            Binding = binding, Visibility = ShaderStage.Fragment,
            Texture = new TextureBindingLayout { SampleType = type, ViewDimension = dimension, Multisampled = multisampled }
        };

    private static BindGroupLayoutEntry SamplerEntry(uint binding, SamplerBindingType type) =>
        new() { Binding = binding, Visibility = ShaderStage.Fragment, Sampler = new SamplerBindingLayout { Type = type } };

    private static BindGroupEntry Entry(uint binding, Buffer buffer, ulong? size = null) => new() { Binding = binding, Buffer = buffer, Size = size };

    private static BindGroupEntry Entry(uint binding, TextureView view) => new() { Binding = binding, TextureView = view };

    private static BindGroupEntry Entry(uint binding, Sampler sampler) => new() { Binding = binding, Sampler = sampler };

    private Buffer CreateBuffer(ulong size, BufferUsage usage) => _device.CreateBuffer(new BufferDescriptor { Size = size, Usage = usage });

    private Texture CreateTexture(uint width, uint height, uint layers, TextureFormat format, TextureUsage usage, uint mips = 1, uint samples = 1) =>
        _device.CreateTexture(new TextureDescriptor
        {
            Size = new Extent3D(width, height, layers), Format = format, Usage = usage, MipLevelCount = mips, SampleCount = samples,
            Dimension = TextureDimension.D2
        });

    private Sampler CreateSampler(FilterMode filter, AddressMode u, AddressMode v, bool mipmaps = true)
    {
        var descriptor = new SamplerDescriptor
        {
            MagFilter = filter, MinFilter = filter, MipmapFilter = mipmaps ? MipmapFilterMode.Linear : MipmapFilterMode.Nearest,
            AddressModeU = u, AddressModeV = v
        };
        return _device.CreateSampler(ref descriptor)!;
    }

    private TextureView Solid(byte r, byte g, byte b, byte a)
    {
        var texture = CreateTexture(1, 1, 1, TextureFormat.RGBA8Unorm, TextureUsage.TextureBinding | TextureUsage.CopyDst);
        _queue.WriteTexture(new TexelCopyTextureInfo { Texture = texture }, new byte[] { r, g, b, a },
            new TexelCopyBufferLayout { BytesPerRow = 4 }, new Extent3D(1, 1, 1));
        return texture.CreateView();
    }

    // Position, normal, both uv sets, colour, joints, weights, tangent: one stream each (see VertexStreams).
    private static WebGpuManagedSpan<VertexBufferLayout> VertexLayout() =>
    [
        Stream(0, VertexFormat.Float32x3, 12), Stream(1, VertexFormat.Float32x3, 12), Stream(2, VertexFormat.Float32x4, 16),
        Stream(3, VertexFormat.Float32x4, 16), Stream(4, VertexFormat.Float32x4, 16), Stream(5, VertexFormat.Float32x4, 16),
        Stream(6, VertexFormat.Float32x4, 16)
    ];

    private static VertexBufferLayout Stream(uint location, VertexFormat format, ulong stride) =>
        new() { ArrayStride = stride, Attributes = [new VertexAttribute { ShaderLocation = location, Offset = 0, Format = format }] };

    // A single-mip, single-layer 2D view (render targets and mip chains).
    private static TextureView Level(Texture texture, uint level, uint layer) => texture.CreateView(new TextureViewDescriptor
    {
        Dimension = TextureViewDimension.D2, BaseMipLevel = level, MipLevelCount = 1, BaseArrayLayer = layer, ArrayLayerCount = 1
    });

    private static TextureView ViewOf(Texture texture, TextureViewDimension dimension) =>
        texture.CreateView(new TextureViewDescriptor { Dimension = dimension });

    private static Color Transparent => new() { R = 0, G = 0, B = 0, A = 0 };

    // Grows a storage buffer to the next power of two; true when it was replaced (bind groups must be rebuilt).
    private bool EnsureStorage(ref Buffer? current, ulong size)
    {
        if (current is not null && current.GetSize() >= size) return false;
        current?.Destroy();
        current = CreateBuffer(Math.Max(256, 1UL << (int)Math.Ceiling(Math.Log2(size))), BufferUsage.Storage | BufferUsage.CopyDst);
        return true;
    }

    private static void Put<T>(List<T?> list, int id, T value) where T : class
    {
        while (list.Count <= id) list.Add(null);
        list[id] = value;
    }
}

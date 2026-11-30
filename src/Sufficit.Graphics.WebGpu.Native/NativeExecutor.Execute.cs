using System.Runtime.InteropServices;
using WebGpuSharp;
using Buffer = WebGpuSharp.Buffer;

namespace Sufficit.Graphics.WebGpu.Native;

internal sealed partial class NativeExecutor
{
    /// <summary>Replays one frame packet into the offscreen target (see <see cref="Resize"/>) and submits it.</summary>
    /// <param name="packet">Packet built by <see cref="FrameBuilder.BuildPacket"/>.</param>
    /// <param name="full">The packet carries every object slot (it answers <see cref="NeedFull"/>).</param>
    internal void Execute(ReadOnlySpan<byte> packet, bool full)
    {
        var words = MemoryMarshal.Cast<byte, uint>(packet);
        var p = new PacketLayout(words);
        ShadowTargets(p.CascadeLayers, p.PointFaceSize, p.PointLayers, p.SpotSize, p.SpotLayers);
        EnsureGlobals((ulong)p.Globals * 4);
        _queue.WriteBuffer(_globalsBuffer, 0, packet.Slice(p.Header * 4, p.Globals * 4));
        if (p.Mirrored) _queue.WriteBuffer(_reflectionGlobals, 0, packet.Slice((p.Header + p.Globals) * 4, p.Globals * 4));
        // Pass matrices at 256-byte steps (dynamic uniform offset alignment); the second half holds the tint pass entries.
        if (_shadowPassBuffer is null || _shadowPassCapacity < Math.Max(1, p.Passes))
        {
            _shadowPassBuffer?.Destroy();
            _shadowPassCapacity = Math.Max(1, p.Passes);
            _shadowPassBuffer = CreateBuffer((ulong)_shadowPassCapacity * 512, BufferUsage.Uniform | BufferUsage.CopyDst);
            _shadowPassGroup = _device.CreateBindGroup(new BindGroupDescriptor { Layout = _layout2, Entries = [Entry(0, _shadowPassBuffer, 64)] });
            _tintPassGroup = _device.CreateBindGroup(new BindGroupDescriptor
            {
                Layout = _layout2Tint, Entries = [Entry(0, _shadowPassBuffer, 64), new BindGroupEntry { Binding = 1, Buffer = _shadowPassBuffer, Offset = (ulong)_shadowPassCapacity * 256, Size = 16 }]
            });
        }
        for (var i = 0; i < p.Passes; i++) _queue.WriteBuffer(_shadowPassBuffer, (ulong)i * 256, packet.Slice(p.PassOffset + i * 64, 64));
        if (p.TintLayers > 0)
            for (var i = 0; i < p.Passes; i++)
                _queue.WriteBuffer(_shadowPassBuffer, (ulong)(_shadowPassCapacity + i) * 256, packet.Slice(p.TintOffset + i * p.TintPassSize * 4, 16));
        // The object buffer holds every slot; C# picks the capacity and resends all slots when it changes.
        var slotsBytes = (ulong)p.Capacity * (ulong)p.ObjectSize * 4;
        var grew = false;
        if (_objectBuffer is null || _objectBuffer.GetSize() != slotsBytes)
        {
            if (_objectBuffer is not null && p.Objects == 0) _needFull = true;
            _objectBuffer?.Destroy();
            _objectBuffer = CreateBuffer(Math.Max(4, slotsBytes), BufferUsage.Storage | BufferUsage.CopyDst);
            grew = true;
        }
        grew |= EnsureStorage(ref _jointBuffer, (ulong)Math.Max(1, p.Joints) * 64);
        grew |= EnsureStorage(ref _weightBuffer, (ulong)Math.Max(1, p.Weights) * 4);
        grew |= EnsureStorage(ref _instanceBuffer, (ulong)Math.Max(1, p.Instances) * 4);
        // The output pass (fog) also reads the light buffers: rebuild its group when they are replaced.
        var lightsGrew = EnsureStorage(ref _localLightBuffer, (ulong)(Math.Max(1, p.LocalLights) * Math.Max(1, p.LightSize) * 4));
        lightsGrew |= EnsureStorage(ref _clusterBuffer, (ulong)Math.Max(1, p.ClusterWords) * 4);
        if (lightsGrew) (grew, _outputGroup) = (true, null);
        grew |= TintTargets(p.TintSize, p.TintLayers, p.TintTableSize);
        if (grew || _bindGroup0 is null) CreateSceneGroups();
        for (int r = 0, o = p.ObjectOffset; r < p.Runs; r++)
        {
            var (start, count) = (words[o / 4], (int)words[o / 4 + 1]);
            _queue.WriteBuffer(_objectBuffer, start * (ulong)p.ObjectSize * 4, packet.Slice(o + 8, count * p.ObjectSize * 4));
            o += 8 + count * p.ObjectSize * 4;
        }
        if (p.Joints > 0) _queue.WriteBuffer(_jointBuffer!, 0, packet.Slice(p.JointOffset, p.Joints * 64));
        if (p.Weights > 0) _queue.WriteBuffer(_weightBuffer!, 0, packet.Slice(p.WeightOffset, p.Weights * 4));
        if (p.Instances > 0) _queue.WriteBuffer(_instanceBuffer!, 0, packet.Slice(p.InstanceOffset, p.Instances * 4));
        if (p.LocalLights > 0) _queue.WriteBuffer(_localLightBuffer!, 0, packet.Slice(p.LightOffset, p.LocalLights * p.LightSize * 4));
        if (p.ClusterWords > 0) _queue.WriteBuffer(_clusterBuffer!, 0, packet.Slice(p.ClusterOffset, p.ClusterWords * 4));
        // The tint table goes with every frame that has tint layers; a frame without them clears it once.
        if (p.TintLayers > 0) _queue.WriteBuffer(_tintBuffer, 0, packet.Slice(p.TintTableOffset, p.TintTableSize * 4));
        else if (_tintActive) _queue.WriteBuffer(_tintBuffer, 0, new byte[p.TintTableSize * 4]);
        _tintActive = p.TintLayers > 0;

        var encoder = _device.CreateCommandEncoder();
        StartTiming(p.GpuTiming);
        // One depth pass per cascade into its layer of the cascade array, one per spot light into the spot array, then one per
        // point-light face into the cube array.
        for (int c = 0, o = p.ShadowOffset / 4 + p.Passes; c < p.Passes; c++)
        {
            var target = c < p.Cascades ? Level(_shadowMap!, 0, (uint)c)
                : c < p.Cascades + p.Spots ? Level(_spotShadowMap!, 0, (uint)(c - p.Cascades))
                : Level(_pointShadowMap!, 0, (uint)(c - p.Cascades - p.Spots));
            var pipelines = c < p.Cascades ? _cascadePipelines : _localPipelines;
            var kind = c < p.Cascades ? RenderPassKind.CascadeShadow : c < p.Cascades + p.Spots ? RenderPassKind.SpotShadow : RenderPassKind.PointShadow;
            o = ShadowPass(encoder, kind, target, pipelines, c, words, o, (int)words[p.ShadowOffset / 4 + c], p.ShadowDrawSize);
        }
        // After every depth pass: the transmissive casters of each pass with a tint layer, then one copy of the layers.
        if (p.TintLayers > 0)
        {
            for (int c = 0, o = p.TintDrawOffset / 4; c < p.Passes; c++)
            {
                var entry = p.TintOffset / 4 + c * p.TintPassSize;
                if (words[entry] > 0) o = TintPass(encoder, Level(_tintMap!, 0, words[entry + 1]), c, words, o, (int)words[entry], p.ShadowDrawSize);
            }
            encoder.CopyTextureToBuffer(new TexelCopyTextureInfo { Texture = _tintMap! },
                new TexelCopyBufferInfo
                {
                    Buffer = _tintBuffer, Layout = new TexelCopyBufferLayout { Offset = (ulong)p.TintTableSize * 4, BytesPerRow = p.TintSize * 4, RowsPerImage = p.TintSize }
                },
                new Extent3D(p.TintSize, p.TintSize, (uint)p.TintLayers));
        }
        if (p.Mirrored) ReflectionPass(encoder, words, p.ReflectionOffset / 4, p.ReflectionDraws, p.DrawSize);

        // Alpha 0 marks background pixels; the output pass paints them with the clear colour.
        // With water or transmission, the opaque pass keeps its targets so the surface can refract a copy of them.
        var target2 = _target!;
        var hdrView = target2.Hdr.CreateView();
        RenderPassColorAttachment Colour(bool load) => new()
        {
            View = target2.Msaa is { } msaa ? msaa.CreateView() : hdrView, ResolveTarget = target2.Msaa is null ? null : hdrView,
            ClearValue = Transparent, LoadOp = load ? LoadOp.Load : LoadOp.Clear,
            StoreOp = target2.Msaa is not null && !p.Split ? StoreOp.Discard : StoreOp.Store
        };
        var pass = BeginPass(encoder, RenderPassKind.Opaque, new RenderPassDescriptor
        {
            ColorAttachments = [Colour(false)],
            // Depth is kept: the water and the output pass (fog) read it.
            DepthStencilAttachment = new RenderPassDepthStencilAttachment
            {
                View = target2.Depth.CreateView(), DepthClearValue = FrameBuilder.DepthClear, DepthLoadOp = LoadOp.Clear, DepthStoreOp = StoreOp.Store
            }
        });
        pass.SetBindGroup(0, _bindGroup0!);
        DrawList(pass, words, p.DrawOffset / 4, p.Split ? p.OpaqueDraws : p.Draws, p.DrawSize, _pipelines);
        if (!p.Split) DrawRain(pass, p.RainDrops);
        pass.End();
        if (p.Split)
        {
            var size = new Extent3D(target2.Width, target2.Height, 1);
            encoder.CopyTextureToTexture(new TexelCopyTextureInfo { Texture = target2.Hdr }, new TexelCopyTextureInfo { Texture = target2.SceneColor }, size);
            var after = BeginPass(encoder, RenderPassKind.Transparent, new RenderPassDescriptor
            {
                ColorAttachments = [Colour(true)],
                DepthStencilAttachment = new RenderPassDepthStencilAttachment { View = target2.Depth.CreateView(), DepthReadOnly = true }
            });
            if (p.Waters > 0) DrawWater(after, packet, words, p.WaterOffset, p.Waters, p.WaterSize);
            after.SetBindGroup(0, _bindGroup0!);
            DrawList(after, words, p.DrawOffset / 4 + p.OpaqueDraws * p.DrawSize, p.Draws - p.OpaqueDraws, p.DrawSize, _pipelines);
            DrawRain(after, p.RainDrops);
            after.End();
        }

        BloomPasses(encoder, p.BloomMips);
        _outputGroup ??= [
            _device.CreateBindGroup(new BindGroupDescriptor
            {
                Layout = _outputPipeline.GetBindGroupLayout(0),
                Entries = [Entry(0, _globalsBuffer), Entry(5, ShadowView(_shadowMap)), Entry(6, _shadowSampler),
                    Entry(7, ViewOf(_envCube, TextureViewDimension.Cube)), Entry(8, _envSampler), Entry(12, ShadowView(_pointShadowMap)),
                    Entry(13, ShadowView(_spotShadowMap)), Entry(14, _localLightBuffer!), Entry(15, _clusterBuffer!)]
            }),
            _device.CreateBindGroup(new BindGroupDescriptor
            {
                Layout = _outputPipeline.GetBindGroupLayout(1),
                Entries = [Entry(0, hdrView), Entry(1, target2.Depth.CreateView()), Entry(2, Level(target2.Bloom, 0, 0))]
            })];
        var output = BeginPass(encoder, RenderPassKind.Output, new RenderPassDescriptor
        {
            ColorAttachments = [new() { View = target2.Output.CreateView(), LoadOp = LoadOp.Clear, StoreOp = StoreOp.Store, ClearValue = Transparent }]
        });
        output.SetPipeline(_outputPipeline);
        output.SetBindGroup(0, _outputGroup[0]);
        output.SetBindGroup(1, _outputGroup[1]);
        output.Draw(3);
        output.End();
        EndGroup(encoder);
        ResolveTiming(encoder);
        _queue.Submit(encoder.Finish());
        ReadTiming();
        if (full) _needFull = false;
        Draws = p.Draws + p.ShadowDraws + p.ReflectionDraws + p.Waters + (p.TintLayers > 0 ? p.TintDraws : 0);
    }

    // Group 0 for the main pass, for the shadow passes (stand-in shadow maps) and for the mirror (its own globals).
    private void CreateSceneGroups()
    {
        BindGroup Group(Buffer globals, TextureView shadowView, TextureView pointView, TextureView spotView) => _device.CreateBindGroup(new BindGroupDescriptor
        {
            Layout = _layout0,
            Entries = [
                Entry(0, globals), Entry(1, _objectBuffer!), Entry(2, _jointBuffer!), Entry(3, _morphBuffer), Entry(4, _weightBuffer!),
                Entry(5, shadowView), Entry(6, _shadowSampler), Entry(7, ViewOf(_envCube, TextureViewDimension.Cube)), Entry(8, _envSampler),
                Entry(9, _envLut.CreateView()), Entry(10, _instanceBuffer!), Entry(11, _target!.SceneColor.CreateView()), Entry(12, pointView),
                Entry(13, spotView), Entry(14, _localLightBuffer!), Entry(15, _clusterBuffer!), Entry(16, _tintBuffer)]
        });
        var shadowArray = ShadowView(_shadowMap);
        var pointArray = ShadowView(_pointShadowMap);
        var spotArray = ShadowView(_spotShadowMap);
        var standIn = ShadowView(null);
        _bindGroup0 = Group(_globalsBuffer, shadowArray, pointArray, spotArray);
        _bindGroup0Shadow = Group(_globalsBuffer, standIn, standIn, standIn);
        _bindGroup0Reflection = Group(_reflectionGlobals, shadowArray, pointArray, spotArray);
    }

    private void EnsureGlobals(ulong size)
    {
        if (_globalsBuffer.GetSize() >= size) return;
        _globalsBuffer.Destroy();
        _globalsBuffer = CreateBuffer(size, BufferUsage.Uniform | BufferUsage.CopyDst);
        (_bindGroup0, _outputGroup) = (null, null);
    }
}

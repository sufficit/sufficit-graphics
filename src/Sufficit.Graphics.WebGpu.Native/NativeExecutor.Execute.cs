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
        SceneFeatures(p.SceneFeatures, p.LikelyFeatures);
        // Header words 43 and 44: the render size (dynamic resolution); 0 means the output size.
        RenderTargets(p.RenderWidth > 0 ? p.RenderWidth : _outputSize.Width, p.RenderHeight > 0 ? p.RenderHeight : _outputSize.Height);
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
        grew |= EnsureStorage(ref _instanceBuffer, (ulong)Math.Max(1, Math.Max(p.Instances, p.InstanceCapacity)) * 4);
        grew |= CullBuffers(p.CullSets, p.CullArgs, p.RecordCapacity);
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
        // The GPU-culled sets follow the pass graph: entries, argument records (counts reset to 0), record upload runs.
        if (p.CullSets > 0) WriteCulling(packet, words, p);
        if (p.LocalLights > 0) _queue.WriteBuffer(_localLightBuffer!, 0, packet.Slice(p.LightOffset, p.LocalLights * p.LightSize * 4));
        if (p.ClusterWords > 0) _queue.WriteBuffer(_clusterBuffer!, 0, packet.Slice(p.ClusterOffset, p.ClusterWords * 4));
        // The tint table goes with every frame that has tint layers; a frame without them clears it once.
        if (p.TintLayers > 0) _queue.WriteBuffer(_tintBuffer, 0, packet.Slice(p.TintTableOffset, p.TintTableSize * 4));
        else if (_tintActive) _queue.WriteBuffer(_tintBuffer, 0, new byte[p.TintTableSize * 4]);
        _tintActive = p.TintLayers > 0;

        var encoder = _device.CreateCommandEncoder();
        StartTiming(p.GpuTiming);
        // Every pass and copy of the frame, in the order of the packet's pass graph (PassGraph).
        RunGraph(encoder, packet, words, p);
        EndGroup(encoder);
        ResolveTiming(encoder);
        _queue.Submit(encoder.Finish());
        ReadTiming();
        if (full) _needFull = false;
        Draws = p.Draws + p.ShadowDraws + p.ReflectionDraws + p.Waters + (p.TintLayers > 0 ? p.TintDraws : 0);
    }

    // The output pipeline without the parts of the shader the frame does not reach (PassGraph.SkipFog and the others).
    private RenderPipeline OutputPipeline(bool scaled, uint skips)
    {
        if (!scaled && skips == 0) return _outputPipeline;
        if (_outputVariants.TryGetValue((scaled, skips), out var ready)) return ready;
        return _outputVariants[(scaled, skips)] = _device.CreateRenderPipelineSync(new RenderPipelineDescriptor
        {
            Layout = null,
            Vertex = new() { Module = _outputModule, EntryPoint = scaled ? "vsOutputScaled" : "vsOutput" },
            Fragment = new FragmentState
            {
                Module = _outputModule, EntryPoint = scaled ? "fsOutputScaled" : "fsOutput",
                Constants = [new ConstantEntry("outputSkips", skips)], Targets = [new() { Format = OutputFormat }]
            }
        });
    }

    // The output pass: fog, ambient occlusion (from the occlusion target), bloom composite and tone mapping into the output texture.
    // A scene rendered below the output size (dynamic resolution) is scaled up by the fsOutputScaled entry point.
    private void OutputPass(CommandEncoder encoder, TextureView hdrView, uint skips)
    {
        var target2 = _target!;
        var scaled = target2.Width != target2.OutputWidth || target2.Height != target2.OutputHeight;
        var pipeline = OutputPipeline(scaled, skips);
        // Each pipeline has its own automatic layout, so its own bind groups.
        if (!ReferenceEquals(_outputGroupPipeline, pipeline)) _outputGroup = null;
        _outputGroupPipeline = pipeline;
        if (_outputGroup is null) _fogGroup = null;
        _outputGroup ??= [
            _device.CreateBindGroup(new BindGroupDescriptor
            {
                Layout = pipeline.GetBindGroupLayout(0),
                Entries = [Entry(0, _globalsBuffer), Entry(5, ShadowView(_shadowMap)), Entry(6, _shadowSampler),
                    Entry(7, ViewOf(_envCube, TextureViewDimension.Cube)), Entry(8, _envSampler), Entry(12, ShadowView(_pointShadowMap)),
                    Entry(13, ShadowView(_spotShadowMap)), Entry(14, _localLightBuffer!), Entry(15, _clusterBuffer!)]
            }),
            _device.CreateBindGroup(new BindGroupDescriptor
            {
                Layout = pipeline.GetBindGroupLayout(1),
                Entries = [Entry(0, hdrView), Entry(1, target2.Depth.CreateView()), Entry(2, Level(target2.Bloom, 0, 0)), Entry(3, (_occlusion ?? _occlusionStandIn).CreateView()),
                    Entry(4, (_fog ?? _fogStandIn).CreateView())]
            })];
        var output = BeginPass(encoder, RenderPassKind.Output, new RenderPassDescriptor
        {
            ColorAttachments = [new() { View = target2.Output.CreateView(), LoadOp = LoadOp.Clear, StoreOp = StoreOp.Store, ClearValue = Transparent }]
        });
        output.SetPipeline(pipeline);
        output.SetBindGroup(0, _outputGroup[0]);
        output.SetBindGroup(1, _outputGroup[1]);
        output.Draw(3);
        output.End();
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
                Entry(13, spotView), Entry(14, _localLightBuffer!), Entry(15, _clusterBuffer!), Entry(16, _tintBuffer),
                Entry(17, _cullSetBuffer), Entry(18, _recordBuffer)]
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
        (_bindGroup0, _outputGroup, _occlusionGroup) = (null, null, null);
    }
}

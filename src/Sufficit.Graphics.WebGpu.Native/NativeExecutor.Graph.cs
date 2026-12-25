using WebGpuSharp;
using G = Sufficit.Graphics.WebGpu.PassGraph;

namespace Sufficit.Graphics.WebGpu.Native;

// Port of runGraph() and graphPass() in sufficit-graphics-webgpu.js: the frame's passes come from the packet's pass graph.
internal sealed partial class NativeExecutor
{
    // Replays the pass graph (PassGraph): draw passes generically, the named operations through their own code.
    private void RunGraph(CommandEncoder encoder, ReadOnlySpan<byte> packet, ReadOnlySpan<uint> words, PacketLayout p)
    {
        var target = _target!;
        var hdrView = target.Hdr.CreateView();
        for (int e = 0, o = p.GraphOffset / 4; e < p.GraphEntries; e++, o += p.GraphEntrySize)
        {
            switch (words[o])
            {
                case G.DrawPass: GraphPass(encoder, packet, words, o, p, hdrView); break;
                case G.CopyScene:
                    encoder.CopyTextureToTexture(new TexelCopyTextureInfo { Texture = target.Hdr }, new TexelCopyTextureInfo { Texture = target.SceneColor },
                        new Extent3D(target.Width, target.Height, 1));
                    break;
                case G.CopyTint:
                    encoder.CopyTextureToBuffer(new TexelCopyTextureInfo { Texture = _tintMap! },
                        new TexelCopyBufferInfo
                        {
                            Buffer = _tintBuffer, Layout = new TexelCopyBufferLayout { Offset = (ulong)p.TintTableSize * 4, BytesPerRow = p.TintSize * 4, RowsPerImage = p.TintSize }
                        },
                        new Extent3D(p.TintSize, p.TintSize, (uint)p.TintLayers));
                    break;
                case G.Bloom: BloomPasses(encoder, (int)words[o + 17]); break;
                case G.Output: OutputPass(encoder, hdrView, words[o + 17]); break;
                case G.Fog: FogPass(encoder, words[o + 17]); break;
                case G.Occlusion: OcclusionPass(encoder, words[o + 17]); break;
                case G.Cull: CullPass(encoder, (RenderPassKind)words[o + 1], (int)words[o + 17]); break;
            }
        }
    }

    // One draw pass of the graph: attachments, bind group roles, then the slice of its draw list with its pipeline table.
    private void GraphPass(CommandEncoder encoder, ReadOnlySpan<byte> packet, ReadOnlySpan<uint> words, int o, PacketLayout p, TextureView hdrView)
    {
        var target = _target!;
        var (color, colorLayer, colorFlags) = (words[o + 2], words[o + 3], words[o + 4]);
        var (depth, depthLayer, depthFlags) = (words[o + 5], words[o + 6], words[o + 7]);
        RenderPassColorAttachment[] colors = color switch
        {
            G.SceneColor => [new()
            {
                View = target.Msaa is { } msaa ? msaa.CreateView() : hdrView, ResolveTarget = target.Msaa is null ? null : hdrView, ClearValue = Transparent,
                LoadOp = (colorFlags & G.ColorLoad) != 0 ? LoadOp.Load : LoadOp.Clear,
                StoreOp = target.Msaa is not null && (colorFlags & G.DiscardMultisampled) != 0 ? StoreOp.Discard : StoreOp.Store
            }],
            G.MirrorColor or G.TintLayer => [new()
            {
                View = color == G.MirrorColor ? target.Reflection.CreateView() : Level(_tintMap!, 0, colorLayer),
                ClearValue = (colorFlags & G.ClearWhite) != 0 ? new Color { R = 1, G = 1, B = 1, A = 1 } : Transparent,
                LoadOp = (colorFlags & G.ColorLoad) != 0 ? LoadOp.Load : LoadOp.Clear, StoreOp = StoreOp.Store
            }],
            _ => []
        };
        RenderPassDepthStencilAttachment? depthAttachment = null;
        if (depth != 0)
        {
            var view = depth switch
            {
                G.SceneDepth => target.Depth.CreateView(),
                G.MirrorDepth => target.ReflectionDepth.CreateView(),
                G.CascadeLayer => Level(_shadowMap!, 0, depthLayer),
                G.SpotLayer => Level(_spotShadowMap!, 0, depthLayer),
                _ => Level(_pointShadowMap!, 0, depthLayer)
            };
            depthAttachment = (depthFlags & G.DepthReadOnly) != 0
                ? new RenderPassDepthStencilAttachment { View = view, DepthReadOnly = true }
                : new RenderPassDepthStencilAttachment
                {
                    View = view, DepthClearValue = BitConverter.UInt32BitsToSingle(words[o + 8]),
                    DepthLoadOp = (depthFlags & G.DepthLoad) != 0 ? LoadOp.Load : LoadOp.Clear,
                    DepthStoreOp = (depthFlags & G.DepthDiscard) != 0 ? StoreOp.Discard : StoreOp.Store
                };
        }
        var pass = BeginPass(encoder, (RenderPassKind)words[o + 1], new RenderPassDescriptor { ColorAttachments = colors, DepthStencilAttachment = depthAttachment });
        var extras = words[o + 16];
        if ((extras & G.Water) != 0) DrawWater(pass, packet, words, p.WaterOffset, p.Waters, p.WaterSize);
        pass.SetBindGroup(0, words[o + 9] switch { G.ShadowGroup => _bindGroup0Shadow!, G.MirrorGroup => _bindGroup0Reflection!, _ => _bindGroup0! });
        var slot = words[o + 11] * 256;
        if (words[o + 10] == G.ShadowPassGroup)
        {
            pass.SetBindGroup(1, _materials[0]!);
            pass.SetBindGroup(2, _shadowPassGroup!, slot);
        }
        else if (words[o + 10] == G.TintPassGroup) pass.SetBindGroup(2, _tintPassGroup!, [slot, slot]);
        var (first, count) = ((int)words[o + 14], (int)words[o + 15]);
        switch (words[o + 13])
        {
            case G.MainDraws or G.MirrorDraws:
                var mirror = words[o + 13] == G.MirrorDraws;
                DrawList(pass, words, (mirror ? p.ReflectionOffset : p.DrawOffset) / 4 + first * p.DrawSize, count, p.DrawSize,
                    words[o + 12] == G.MirrorPipelines ? _reflectionPipelines : _pipelines);
                break;
            case G.ShadowDraws:
                ShadowDraws(pass, words[o + 12] == G.CascadeShadowPipelines ? _cascadePipelines : _localPipelines, words,
                    p.ShadowOffset / 4 + p.Passes + first * p.ShadowDrawSize, count, p.ShadowDrawSize);
                break;
            case G.TintDraws:
                TintDraws(pass, words, p.TintDrawOffset / 4 + first * p.ShadowDrawSize, count, p.ShadowDrawSize);
                break;
        }
        if ((extras & G.Rain) != 0) DrawRain(pass, p.RainDrops);
        pass.End();
    }
}

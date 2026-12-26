namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// The render graph of a frame as data (M4): one <see cref="EntryWords"/>-word entry per step, in submission order, last in
/// the packet. The executors walk this list instead of hard-coding each pass: a draw step names its attachments (target
/// and layer, load and store), the bind group roles, the pipeline table and the slice of a draw list it replays, so a new
/// pass that draws with existing targets and pipelines needs no executor code. Steps that are not draw lists (the
/// opaque-scene copy, the tint copy, the bloom chain, the ambient occlusion and the output composite) are named operations.
/// </summary>
internal sealed class PassGraph
{
    /// <summary>
    /// Words per entry: 0 operation, 1 pass kind (<see cref="RenderPassKind"/>), 2 colour target, 3 colour layer, 4 colour
    /// flags, 5 depth target, 6 depth layer, 7 depth flags, 8 depth clear value (float bits), 9 group 0 role, 10 group 2
    /// role, 11 shadow pass slot (dynamic offsets of group 2), 12 pipeline table, 13 draw list, 14 first draw, 15 draw
    /// count, 16 extras, 17 argument.
    /// </summary>
    internal const int EntryWords = 18;

    /// <summary>Operations (word 0).</summary>
    internal const uint DrawPass = 0, CopyScene = 1, CopyTint = 2, Bloom = 3, Output = 4, Occlusion = 5, Cull = 6, Fog = 7;

    /// <summary>Colour targets (word 2): none, the scene HDR (through MSAA when the executor multisamples), the mirror, a tint layer.</summary>
    internal const uint NoTarget = 0, SceneColor = 1, MirrorColor = 2, TintLayer = 3;

    /// <summary>Colour flags (word 4): load instead of clear, clear to white instead of transparent black, discard the multisampled colour after resolving.</summary>
    internal const uint ColorLoad = 1, ClearWhite = 2, DiscardMultisampled = 4;

    /// <summary>Depth targets (word 5): the scene depth, the mirror depth, a layer of the cascade, spot or point-light array.</summary>
    internal const uint SceneDepth = 1, MirrorDepth = 2, CascadeLayer = 3, SpotLayer = 4, PointLayer = 5;

    /// <summary>Depth flags (word 7): load instead of clear, read-only (no load or store), discard instead of store.</summary>
    internal const uint DepthLoad = 1, DepthReadOnly = 2, DepthDiscard = 4;

    /// <summary>Group 0 roles (word 9): the scene group, the shadow group (1x1 stand-ins for the maps being written), the mirror group.</summary>
    internal const uint SceneGroup = 0, ShadowGroup = 1, MirrorGroup = 2;

    /// <summary>Group 2 roles (word 10): none, the shadow pass matrix, the tint pass matrix and entry.</summary>
    internal const uint NoGroup = 0, ShadowPassGroup = 1, TintPassGroup = 2;

    /// <summary>Pipeline tables (word 12): scene, mirror, cascade shadow, local (spot and point) shadow, tint.</summary>
    internal const uint ScenePipelines = 0, MirrorPipelines = 1, CascadeShadowPipelines = 2, LocalShadowPipelines = 3, TintPipeline = 4;

    /// <summary>Draw lists (word 13): none, the main draws, the shadow draws, the mirror draws, the tint draws.</summary>
    internal const uint NoDraws = 0, MainDraws = 1, ShadowDraws = 2, MirrorDraws = 3, TintDraws = 4;

    /// <summary>Extras (word 16): water surfaces before the draws, rain after them.</summary>
    internal const uint Water = 1, Rain = 2;

    /// <summary>
    /// Parts of the output shader this frame does not reach (argument of <see cref="Output"/>, the WGSL override
    /// <c>outputSkips</c>): the fog, the full-resolution fog march, the skybox. 0 keeps everything.
    /// </summary>
    internal const uint SkipFog = 1, SkipFogMarch = 2, SkipSky = 4;

    /// <summary>
    /// Adds the sharpening (<see cref="SceneLighting.Sharpness"/>) to the output shader, in the same argument. It is a part
    /// to add, not to skip, so frames without it keep their pipelines; the browser draws unsharpened until its variant is ready.
    /// </summary>
    internal const uint AddSharpen = 8;

    /// <summary>Adds the depth of field (<see cref="SceneLighting.DepthOfField"/>) to the output shader, like <see cref="AddSharpen"/>.</summary>
    internal const uint AddDepthOfField = 16;

    private readonly List<uint> _words = [];

    /// <summary>Entries this frame.</summary>
    internal int Count => _words.Count / EntryWords;

    /// <summary>Words of the section.</summary>
    internal int Words => _words.Count;

    /// <summary>
    /// Describes the frame: every shadow pass that runs, the tint passes and their copy, the mirror, the opaque pass, the copy and the
    /// pass after it when something refracts, bloom, the ambient occlusion and the output, in the order the executors submit
    /// them. <paramref name="occlusionScale"/> is the occlusion target's resolution divisor (the argument; 0: no pass).
    /// <paramref name="culledSets"/> GPU-culled instance sets put the culling compute pass first (<see cref="GpuInstanceSets"/>).
    /// <paramref name="fogScale"/> is the divisor of the reduced fog pass (0: the output pass integrates the fog).
    /// <paramref name="outputSkips"/> names the parts of the output shader the frame does not reach (its argument).
    /// </summary>
    internal void Build(ShadowPasses shadows, TintPasses tint, bool mirror, int mirrorDraws, int opaqueDraws, int draws, bool split,
        bool water, bool rain, uint bloomMips, uint occlusionScale = 0, int culledSets = 0, uint fogScale = 0, uint outputSkips = 0)
    {
        _words.Clear();
        // GPU culling first: every list it writes is drawn by a later pass (the argument is the set count).
        if (culledSets > 0) Add(Cull, RenderPassKind.Culling, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, (uint)culledSets);
        var first = 0u;
        for (var pass = 0; pass < shadows.Counts.Count; pass++)
        {
            var (kind, target, layer, pipelines) = pass < shadows.CascadePasses ? (RenderPassKind.CascadeShadow, CascadeLayer, pass, CascadeShadowPipelines)
                : pass < shadows.CascadePasses + shadows.SpotPasses ? (RenderPassKind.SpotShadow, SpotLayer, pass - shadows.CascadePasses, LocalShadowPipelines)
                : (RenderPassKind.PointShadow, PointLayer, pass - shadows.CascadePasses - shadows.SpotPasses, LocalShadowPipelines);
            var count = shadows.Counts[pass];
            // A pass whose layer still holds its casters (shadow map caching) is not submitted; its layer is left as it is.
            if (!shadows.Rendered[pass]) continue;
            Add(DrawPass, kind, NoTarget, 0, 0, target, (uint)layer, 0, 1, ShadowGroup, ShadowPassGroup, (uint)pass, pipelines, ShadowDraws, first, count, 0, 0);
            first += count;
        }
        if (tint.Layers > 0)
        {
            first = 0;
            for (var pass = 0; pass < shadows.Counts.Count; pass++)
            {
                var (count, layer) = tint.Pass(pass);
                if (count == 0) continue;
                Add(DrawPass, RenderPassKind.TransmissiveShadow, TintLayer, layer, ClearWhite, NoTarget, 0, 0, 0, SceneGroup, TintPassGroup, (uint)pass,
                    TintPipeline, TintDraws, first, count, 0, 0);
                first += count;
            }
            Add(CopyTint, RenderPassKind.TransmissiveShadow, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        }
        if (mirror)
            Add(DrawPass, RenderPassKind.Reflection, MirrorColor, 0, 0, MirrorDepth, 0, DepthDiscard, FrameBuilder.DepthClear, MirrorGroup, NoGroup, 0,
                MirrorPipelines, MirrorDraws, 0, (uint)mirrorDraws, 0, 0);
        Add(DrawPass, RenderPassKind.Opaque, SceneColor, 0, split ? 0 : DiscardMultisampled, SceneDepth, 0, 0, FrameBuilder.DepthClear, SceneGroup, NoGroup, 0,
            ScenePipelines, MainDraws, 0, (uint)(split ? opaqueDraws : draws), split || !rain ? 0 : Rain, 0);
        if (split)
        {
            Add(CopyScene, RenderPassKind.SceneCopy, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
            Add(DrawPass, RenderPassKind.Transparent, SceneColor, 0, ColorLoad, SceneDepth, 0, DepthReadOnly, 0, SceneGroup, NoGroup, 0,
                ScenePipelines, MainDraws, (uint)opaqueDraws, (uint)(draws - opaqueDraws), (water ? Water : 0) | (rain ? Rain : 0), 0);
        }
        if (bloomMips > 0) Add(Bloom, RenderPassKind.Bloom, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, bloomMips);
        if (occlusionScale > 0) Add(Occlusion, RenderPassKind.AmbientOcclusion, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, occlusionScale);
        if (fogScale > 0) Add(Fog, RenderPassKind.Fog, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, fogScale);
        Add(Output, RenderPassKind.Output, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, outputSkips);
    }

    /// <summary>Writes the section; returns the new offset.</summary>
    internal int Write(Span<float> words, int offset) => PacketWords.Copy(_words, words, offset);

    private void Add(uint op, RenderPassKind kind, uint color, uint colorLayer, uint colorFlags, uint depth, uint depthLayer, uint depthFlags, float depthClear,
        uint group0, uint group2, uint slot, uint pipelines, uint list, uint first, uint count, uint extras, uint argument)
    {
        _words.Add(op); _words.Add((uint)kind); _words.Add(color); _words.Add(colorLayer); _words.Add(colorFlags); _words.Add(depth);
        _words.Add(depthLayer); _words.Add(depthFlags); _words.Add(BitConverter.SingleToUInt32Bits(depthClear)); _words.Add(group0); _words.Add(group2);
        _words.Add(slot); _words.Add(pipelines); _words.Add(list); _words.Add(first); _words.Add(count); _words.Add(extras); _words.Add(argument);
    }
}

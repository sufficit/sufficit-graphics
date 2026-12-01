namespace Sufficit.Graphics.WebGpu.Native;

/// <summary>
/// Section sizes and byte offsets of a frame packet, read only from its self-describing header (see
/// <see cref="FrameBuilder"/>). Same arithmetic as <c>execute()</c> in the browser executor; no layout constant is
/// hard-coded here.
/// </summary>
internal readonly record struct PacketLayout
{
    /// <summary>Reads the header of <paramref name="words"/>.</summary>
    internal PacketLayout(ReadOnlySpan<uint> words)
    {
        if (words.Length < 38 || words[0] < 38 || words.Length < words[0])
            throw new ArgumentException("The packet is shorter than its header.", nameof(words));
        (Header, Draws, Objects, Joints, Weights, ShadowDraws, Globals, InstancesDrawn) =
            ((int)words[0], (int)words[1], (int)words[2], (int)words[3], (int)words[4], (int)words[5], (int)words[6], (int)words[7]);
        (ObjectSize, DrawSize, ShadowDrawSize, ReflectionDraws, Waters, WaterSize, OpaqueDraws, Mirrored) =
            ((int)words[8], (int)words[9], (int)words[10], (int)words[11], (int)words[12], (int)words[13], (int)words[14], words[15] != 0);
        (RainDrops, Runs, Capacity, Instances, OpaqueCopy, Cascades, BloomMips, PointFaces) =
            (words[16], (int)words[17], (int)words[18], (int)words[19], words[20] == 1, (int)words[21], (int)words[22], (int)words[23]);
        (PointFaceSize, PointLayers, CascadeLayers) = (words[24], words[25], words[26]);
        (Spots, SpotSize, SpotLayers) = ((int)words[27], words[28], words[29]);
        (LocalLights, LightSize, ClusterWords) = ((int)words[30], (int)words[31], (int)words[32]);
        (TintLayers, TintSize, TintDraws, TintPassSize, TintTableSize) = ((int)words[33], words[34], (int)words[35], (int)words[36], (int)words[37]);
        // Header word 38 (when the header has it): GPU timing requested for this frame.
        GpuTiming = Header > 38 && words[38] != 0;
        PassOffset = (Header + Globals * (Mirrored ? 2 : 1)) * 4;
        ObjectOffset = PassOffset + Passes * 64;
        JointOffset = ObjectOffset + (Runs * 2 + Objects * ObjectSize) * 4;
        WeightOffset = JointOffset + Joints * 64;
        InstanceOffset = WeightOffset + Weights * 4;
        DrawOffset = InstanceOffset + Instances * 4;
        ShadowOffset = DrawOffset + Draws * DrawSize * 4;
        ReflectionOffset = ShadowOffset + (Passes + ShadowDraws * ShadowDrawSize) * 4;
        WaterOffset = ReflectionOffset + ReflectionDraws * DrawSize * 4;
        // Local lights and cluster words come last; a section of size 0 means "unchanged, keep the previous copy".
        LightOffset = WaterOffset + Waters * WaterSize * 4;
        ClusterOffset = LightOffset + LocalLights * LightSize * 4;
        // Transmissive shadows come last, only when a pass has tint layers: per-pass entries, the table, then the tint draws.
        TintOffset = ClusterOffset + ClusterWords * 4;
        TintTableOffset = TintOffset + (TintLayers > 0 ? Passes * TintPassSize * 4 : 0);
        TintDrawOffset = TintTableOffset + (TintLayers > 0 ? TintTableSize * 4 : 0);
        // The pass graph comes last: [39] entries of [40] words (see PassGraph).
        GraphOffset = TintDrawOffset + (TintLayers > 0 ? TintDraws * ShadowDrawSize * 4 : 0);
        (GraphEntries, GraphEntrySize) = Header > 40 ? ((int)words[39], (int)words[40]) : (0, 0);
        // Header word 41 (when the header has it): the scene's shader features; without it, every feature.
        SceneFeatures = Header > 41 ? words[41] : uint.MaxValue;
        // Header word 42: scene features that may turn on soon; their pipelines are compiled in the background.
        LikelyFeatures = Header > 42 ? words[42] : 0;
        // Header words 43 and 44: the render size (dynamic resolution); 0 means the output size.
        (RenderWidth, RenderHeight) = Header > 44 ? (words[43], words[44]) : (0u, 0u);
        // Header word 45: the canvas scale the browser's dynamic resolution asks for (thousandths; 0: full). The native
        // executor ignores it: a window or an offscreen target is sized by its host (NativeRenderer is given the size).
        CanvasScaleRequest = Header > 45 ? words[45] : 0;
        // Header words 46 to 51: GPU-culled instance sets (GpuInstanceSets); their sections follow the pass graph.
        (CullSets, CullSetSize, CullArgs) = Header > 51 ? ((int)words[46], (int)words[47], (int)words[48]) : (0, 0, 0);
        (InstanceCapacity, RecordCapacity, RecordRuns) = Header > 51 ? ((int)words[49], (int)words[50], (int)words[51]) : (0, 0, 0);
        CullOffset = GraphOffset + GraphEntries * GraphEntrySize * 4;
        ArgsOffset = CullOffset + CullSets * CullSetSize * 4;
        RecordOffset = ArgsOffset + CullArgs * 20;
        var end = RecordOffset;
        for (var r = 0; r < RecordRuns; r++) end += 8 + (int)words[end / 4 + 1] * 48;
        Length = end;
    }

    /// <summary>Shader features of the scene (header word 41), or-ed into every scene pipeline's <c>features</c> constant.</summary>
    internal uint SceneFeatures { get; }

    /// <summary>The render size (header words 43 and 44; 0: the output size), below it with dynamic resolution.</summary>
    internal uint RenderWidth { get; }

    /// <inheritdoc cref="RenderWidth" />
    internal uint RenderHeight { get; }

    /// <summary>Header word 45: the canvas scale asked for in thousandths (0: full). Read for completeness; the native executor does not resize its surface.</summary>
    internal uint CanvasScaleRequest { get; }

    /// <summary>Scene features that may turn on (header word 42): the executor prepares those pipelines ahead of time.</summary>
    internal uint LikelyFeatures { get; }

    /// <summary>Pass graph entries and words per entry (header words 39 and 40).</summary>
    internal int GraphEntries { get; }
    /// <inheritdoc cref="GraphEntries" />
    internal int GraphEntrySize { get; }
    /// <summary>Byte offset of the pass graph.</summary>
    internal int GraphOffset { get; }

    /// <summary>C# asks for timestamp queries on every render pass of this frame (header word 38).</summary>
    internal bool GpuTiming { get; }

    /// <summary>Shadow passes with transmissive casters (tint layers this frame; 0: no tint) and the layer size in texels.</summary>
    internal int TintLayers { get; }
    /// <inheritdoc cref="TintLayers" />
    internal uint TintSize { get; }
    /// <summary>Tint draws (shadow draw size each), words per tint pass entry and words of the tint table.</summary>
    internal int TintDraws { get; }
    /// <inheritdoc cref="TintDraws" />
    internal int TintPassSize { get; }
    /// <inheritdoc cref="TintDraws" />
    internal int TintTableSize { get; }
    /// <summary>Byte offsets of the tint pass entries, the tint table and the tint draws.</summary>
    internal int TintOffset { get; }
    /// <inheritdoc cref="TintOffset" />
    internal int TintTableOffset { get; }
    /// <inheritdoc cref="TintOffset" />
    internal int TintDrawOffset { get; }

    /// <summary>Local (point and spot) lights carried by this packet (0: unchanged).</summary>
    internal int LocalLights { get; }
    /// <summary>Words per local light.</summary>
    internal int LightSize { get; }
    /// <summary>Cluster words (grid, then light lists) carried by this packet (0: unchanged).</summary>
    internal int ClusterWords { get; }

    /// <summary>Header and globals sizes in words.</summary>
    internal int Header { get; }
    /// <inheritdoc cref="Header" />
    internal int Globals { get; }
    /// <summary>Main draws (opaque first, then blended), updated object slots, joints, morph weights and shadow draws.</summary>
    internal int Draws { get; }
    /// <inheritdoc cref="Draws" />
    internal int Objects { get; }
    /// <inheritdoc cref="Draws" />
    internal int Joints { get; }
    /// <inheritdoc cref="Draws" />
    internal int Weights { get; }
    /// <inheritdoc cref="Draws" />
    internal int ShadowDraws { get; }
    /// <summary>Instances drawn after culling (statistics).</summary>
    internal int InstancesDrawn { get; }
    /// <summary>Entry sizes in words: object slot, draw, shadow draw and water block.</summary>
    internal int ObjectSize { get; }
    /// <inheritdoc cref="ObjectSize" />
    internal int DrawSize { get; }
    /// <inheritdoc cref="ObjectSize" />
    internal int ShadowDrawSize { get; }
    /// <inheritdoc cref="ObjectSize" />
    internal int WaterSize { get; }
    /// <summary>Mirror pass draws, water surfaces and the opaque share of the main draws.</summary>
    internal int ReflectionDraws { get; }
    /// <inheritdoc cref="ReflectionDraws" />
    internal int Waters { get; }
    /// <inheritdoc cref="ReflectionDraws" />
    internal int OpaqueDraws { get; }
    /// <summary>A second globals block for the mirror pass follows the first.</summary>
    internal bool Mirrored { get; }
    /// <summary>Rain streaks to draw.</summary>
    internal uint RainDrops { get; }
    /// <summary>Object update runs, slot capacity and instance indices.</summary>
    internal int Runs { get; }
    /// <inheritdoc cref="Runs" />
    internal int Capacity { get; }
    /// <inheritdoc cref="Runs" />
    internal int Instances { get; }
    /// <summary>Transmissive materials need a copy of the opaque scene (the main pass is split around it).</summary>
    internal bool OpaqueCopy { get; }
    /// <summary>Cascade (or spot) shadow passes, bloom mips and point-light face passes.</summary>
    internal int Cascades { get; }
    /// <inheritdoc cref="Cascades" />
    internal int BloomMips { get; }
    /// <inheritdoc cref="Cascades" />
    internal int PointFaces { get; }
    /// <summary>Point-shadow face size, point-shadow layers and cascade layers to allocate.</summary>
    internal uint PointFaceSize { get; }
    /// <inheritdoc cref="PointFaceSize" />
    internal uint PointLayers { get; }
    /// <inheritdoc cref="PointFaceSize" />
    internal uint CascadeLayers { get; }
    /// <summary>Spot-light shadow passes (after the cascades), their size in texels and the spot layers to allocate.</summary>
    internal int Spots { get; }
    /// <inheritdoc cref="Spots" />
    internal uint SpotSize { get; }
    /// <inheritdoc cref="Spots" />
    internal uint SpotLayers { get; }
    /// <summary>Every shadow pass: cascades first, then spot lights, then point-light faces.</summary>
    internal int Passes => Cascades + Spots + PointFaces;
    /// <summary>The main pass is split around a copy of the opaque scene (water or transmission).</summary>
    internal bool Split => Waters > 0 || OpaqueCopy;
    /// <summary>Byte offsets of each section.</summary>
    internal int PassOffset { get; }
    /// <inheritdoc cref="PassOffset" />
    internal int ObjectOffset { get; }
    /// <inheritdoc cref="PassOffset" />
    internal int JointOffset { get; }
    /// <inheritdoc cref="PassOffset" />
    internal int WeightOffset { get; }
    /// <inheritdoc cref="PassOffset" />
    internal int InstanceOffset { get; }
    /// <inheritdoc cref="PassOffset" />
    internal int DrawOffset { get; }
    /// <inheritdoc cref="PassOffset" />
    internal int ShadowOffset { get; }
    /// <inheritdoc cref="PassOffset" />
    internal int ReflectionOffset { get; }
    /// <inheritdoc cref="PassOffset" />
    internal int WaterOffset { get; }
    /// <inheritdoc cref="PassOffset" />
    internal int LightOffset { get; }
    /// <inheritdoc cref="PassOffset" />
    internal int ClusterOffset { get; }
    /// <summary>Header word 46: GPU-culled instance sets in this packet (their entries follow the pass graph).</summary>
    internal int CullSets { get; }
    /// <summary>Header word 47: words per set entry.</summary>
    internal int CullSetSize { get; }
    /// <summary>Header word 48: indirect argument records (5 words each).</summary>
    internal int CullArgs { get; }
    /// <summary>Header word 49: entries the instance buffer needs (the list sent, then the culling pass's regions).</summary>
    internal int InstanceCapacity { get; }
    /// <summary>Header word 50: records the shared instance record buffer holds (48 bytes each).</summary>
    internal int RecordCapacity { get; }
    /// <summary>Header word 51: record upload runs (first record, count, then the records).</summary>
    internal int RecordRuns { get; }
    /// <summary>Byte offsets of the set entries, the argument records and the record runs.</summary>
    internal int CullOffset { get; }
    /// <inheritdoc cref="CullOffset" />
    internal int ArgsOffset { get; }
    /// <inheritdoc cref="CullOffset" />
    internal int RecordOffset { get; }
    /// <summary>Total bytes described by the header (equals the packet size).</summary>
    internal int Length { get; }
}

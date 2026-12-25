using System.Diagnostics;
using WebGpuSharp;

namespace Sufficit.Graphics.WebGpu.Native;

// Port of createPipeline(), sceneShaderFeatures(), variant(), ready(), compileVariant(), choose(), activate(),
// reportCompile(), buildPipeline() and pipelineDescriptor() in sufficit-graphics-webgpu.js: scene pipelines are kept per
// variant of the scene's shader features, new variants compile with CreateRenderPipelineAsync while frames keep drawing.
internal sealed partial class NativeExecutor
{
    private const int MaxVariants = 4;
    // The arguments of each scene pipeline, kept to compile it for every variant.
    private readonly List<PipelineArgs?> _pipelineArgs = [];
    private readonly Dictionary<uint, PipelineVariant> _variants = [];
    // The table in use (the active variant's), read by GraphPass.
    private List<RenderPipeline?> _pipelines = [];
    private uint? _sceneFeatures, _activeFeatures, _warmFeatures;

    /// <summary>
    /// When a variant is not ready, compile it synchronously instead of drawing with the pipelines in use: offscreen
    /// <c>Render</c> returns exactly the frame asked for. A window (<c>Present</c>) clears it and keeps drawing.
    /// </summary>
    internal bool ExactPipelines { get; set; } = true;

    /// <summary>Where compile times go (the renderer's log, which outlives executors replaced by recovery).</summary>
    internal PipelineCompileLog? Compilations { get; set; }

    /// <summary>Main and mirror pipelines for one C# pipeline key.</summary>
    /// <remarks><paramref name="overdraw"/>: the Overdraw debug view (C# recreates every pipeline with it): add one per shaded fragment, no depth test.
    /// <paramref name="features"/>: the material's shader features (ShaderFeatures), or-ed with the scene's (header word 41).
    /// Before the first packet of a load nothing is compiled; afterwards a new pipeline is compiled at once for the features
    /// in use and in the background for the other prepared variants. Mirror pipelines keep every feature.</remarks>
    internal void CreatePipeline(int id, bool blend, bool cull, string topology, bool mask, string? label = null, bool overdraw = false,
        uint features = uint.MaxValue)
    {
        CreateReflectionPipeline(id, blend, cull, topology);
        var args = new PipelineArgs(blend, cull, topology, mask, label, overdraw, features);
        Set(_pipelineArgs, id, args);
        foreach (var variant in _variants.Values)
        {
            if (ReferenceEquals(variant.Table, _pipelines)) Set(variant.Table, id, BuildPipeline(args, variant.Features));
            else
            {
                Set(variant.Table, id, null);
                CompileVariant(variant);
            }
        }
    }

    // The scene's shader features (header word 41) and those likely to turn on (word 42). The first packet of a load
    // compiles synchronously; later changes compile in the background and draw with the pipelines in use, or with a
    // ready variant that has more features (a set bit only adds code without effect), until the exact one is ready.
    private void SceneFeatures(uint scene, uint likely)
    {
        PollVariants();
        if (_activeFeatures is null)
        {
            var variant = Variant(scene);
            var started = Stopwatch.GetTimestamp();
            for (var id = 0; id < _pipelineArgs.Count; id++)
                if (_pipelineArgs[id] is { } args) Set(variant.Table, id, BuildPipeline(args, scene));
            ReportCompile(variant, Stopwatch.GetElapsedTime(started).TotalMilliseconds, background: false);
            Activate(variant);
        }
        else if (_sceneFeatures != scene)
        {
            _sceneFeatures = scene;
            var variant = Variant(scene);
            CompileVariant(variant);
            Choose(scene);
            if (ExactPipelines && (_activeFeatures.Value & scene) != scene) CompileNow(variant);
        }
        _sceneFeatures = scene;
        var warm = scene | likely;
        if (warm != _warmFeatures && !ExactPipelines)
        {
            _warmFeatures = warm;
            if (warm != scene) CompileVariant(Variant(warm));
        }
    }

    private PipelineVariant Variant(uint features)
    {
        if (!_variants.TryGetValue(features, out var variant)) _variants[features] = variant = new PipelineVariant(features);
        variant.Used = Stopwatch.GetTimestamp();
        return variant;
    }

    // A variant is ready when every pipeline id has its compiled pipeline.
    private bool Ready(PipelineVariant variant)
    {
        for (var id = 0; id < _pipelineArgs.Count; id++)
            if (_pipelineArgs[id] is not null && (id >= variant.Table.Count || variant.Table[id] is null)) return false;
        return true;
    }

    // Starts the asynchronous compilation of the pipelines a variant lacks.
    private void CompileVariant(PipelineVariant variant)
    {
        for (var id = 0; id < _pipelineArgs.Count; id++)
        {
            if (_pipelineArgs[id] is not { } args || (id < variant.Table.Count && variant.Table[id] is not null)) continue;
            if (variant.Pending.Exists(p => p.Id == id && ReferenceEquals(p.Args, args))) continue;
            if (variant.Pending.Count == 0) variant.Started = Stopwatch.GetTimestamp();
            var task = _device.CreateRenderPipelineAsync(Descriptor(args, variant.Features));
            // Observed here so a compilation abandoned with the device never surfaces as an unobserved exception.
            task.ContinueWith(static t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);
            variant.Pending.Add((id, args, task));
        }
    }

    // The offscreen fallback: what the variant lacks, compiled synchronously, then used.
    private void CompileNow(PipelineVariant variant)
    {
        var started = Stopwatch.GetTimestamp();
        for (var id = 0; id < _pipelineArgs.Count; id++)
            if (_pipelineArgs[id] is { } args && (id >= variant.Table.Count || variant.Table[id] is null)) Set(variant.Table, id, BuildPipeline(args, variant.Features));
        variant.Pending.Clear();
        ReportCompile(variant, Stopwatch.GetElapsedTime(started).TotalMilliseconds, background: false);
        Activate(variant);
    }

    // Collects finished compilations (the renderer processes Dawn's events before each frame); a variant that became ready
    // reports its time and may be swapped in.
    private void PollVariants()
    {
        foreach (var variant in _variants.Values)
        {
            if (variant.Pending.Count == 0) continue;
            for (var i = variant.Pending.Count - 1; i >= 0; i--)
            {
                var (id, args, task) = variant.Pending[i];
                if (!task.IsCompleted) continue;
                variant.Pending.RemoveAt(i);
                // A pipeline replaced meanwhile: the stale result is dropped. A failure compiles synchronously, so its
                // validation error is reported as usual.
                if (!ReferenceEquals(_pipelineArgs[id], args) || (id < variant.Table.Count && variant.Table[id] is not null)) continue;
                Set(variant.Table, id, task.IsCompletedSuccessfully ? task.Result : BuildPipeline(args, variant.Features));
            }
            if (variant.Pending.Count == 0 && Ready(variant))
                ReportCompile(variant, Stopwatch.GetElapsedTime(variant.Started).TotalMilliseconds, background: true);
        }
        if (_sceneFeatures is { } scene) Choose(scene);
    }

    // Draws with the exact variant when it is ready, otherwise with the smallest ready variant that includes the scene's
    // features, otherwise with the pipelines in use. Unused variants beyond four are released.
    private void Choose(uint scene)
    {
        PipelineVariant? best = null;
        foreach (var variant in _variants.Values)
        {
            if ((variant.Features & scene) != scene || !Ready(variant)) continue;
            if (best is null || uint.PopCount(variant.Features) < uint.PopCount(best.Features)) best = variant;
        }
        if (best is not null && !ReferenceEquals(best.Table, _pipelines)) Activate(best);
        if (_variants.Count <= MaxVariants) return;
        var unused = new List<PipelineVariant>();
        foreach (var variant in _variants.Values)
            if (variant.Features != _activeFeatures && variant.Features != scene && variant.Features != _warmFeatures && variant.Pending.Count == 0) unused.Add(variant);
        unused.Sort((a, b) => a.Used.CompareTo(b.Used));
        for (var i = 0; i < unused.Count && _variants.Count > MaxVariants; i++) _variants.Remove(unused[i].Features);
    }

    private void Activate(PipelineVariant variant)
    {
        _activeFeatures = variant.Features;
        _pipelines = variant.Table;
        variant.Used = Stopwatch.GetTimestamp();
    }

    private void ReportCompile(PipelineVariant variant, double ms, bool background)
    {
        var count = 0;
        foreach (var args in _pipelineArgs) if (args is not null) count++;
        if (count > 0) Compilations?.Record(new PipelineCompilation(variant.Features, count, ms, background));
    }

    // Every variant goes with the scene's pipelines: the next packet compiles the new scene's as the first one did.
    private void ClearPipelines()
    {
        _pipelineArgs.Clear();
        _variants.Clear();
        _pipelines = [];
        (_sceneFeatures, _activeFeatures, _warmFeatures) = (null, null, null);
    }

    private RenderPipeline BuildPipeline(PipelineArgs args, uint scene) => _device.CreateRenderPipelineSync(Descriptor(args, scene));

    private RenderPipelineDescriptor Descriptor(PipelineArgs args, uint scene)
    {
        // Alpha-to-coverage needs MSAA: the executor knows its sample count, C# only flags masked materials.
        var coverage = args.Mask && _samples > 1;
        return new RenderPipelineDescriptor
        {
            Label = args.Label ?? default(WGPURefText),
            Layout = _pipelineLayout,
            Vertex = new()
            {
                Module = _module, EntryPoint = "vs", Buffers = VertexLayout(),
                Constants = [new ConstantEntry("stillVertices", (args.Features & (uint)ShaderFeatures.StillVertices) != 0 ? 1 : 0)]
            },
            Fragment = new FragmentState
            {
                Module = _module, EntryPoint = "fs",
                Constants = [new ConstantEntry("alphaToCoverage", coverage ? 1 : 0), new ConstantEntry("features", args.Features | scene)],
                Targets = [new() { Format = Hdr, Blend = args.Overdraw ? AddBlend : args.Blend ? AlphaBlend : null }]
            },
            Primitive = Primitive(args.Topology, args.Cull, FrontFace.CCW),
            DepthStencil = new DepthStencilState
            {
                Format = _depthFormat, DepthWriteEnabled = args.Blend || args.Overdraw ? OptionalBool.False : OptionalBool.True,
                DepthCompare = args.Overdraw ? CompareFunction.Always : _depthCompare
            },
            Multisample = new() { Count = (uint)_samples, AlphaToCoverageEnabled = coverage }
        };
    }

    private static void Set<T>(List<T?> list, int id, T? value) where T : class
    {
        while (list.Count <= id) list.Add(null);
        list[id] = value;
    }
}

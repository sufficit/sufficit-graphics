namespace Sufficit.Graphics.WebGpu;

/// <summary>Renderer statistics.</summary>
/// <param name="Adapter">GPU adapter description.</param>
/// <param name="Draws">Draw calls in the last frame.</param>
/// <param name="Fps">Frames per second.</param>
/// <param name="FrameBytes">Size of the last frame packet sent from C#.</param>
/// <param name="Instances">Instances drawn in the main pass after culling.</param>
/// <param name="CSharpMs">Smoothed time from requesting a frame to receiving its packet from C# (update plus encoding).</param>
/// <param name="EncodeMs">Smoothed time the JS executor spends uploading and encoding GPU commands.</param>
/// <param name="UpdatedObjects">Object slots re-sent in the last frame (only those that changed).</param>
/// <param name="Resident">Meshes, materials and textures currently held on the GPU.</param>
/// <param name="Released">Meshes, materials and textures released since the scene was loaded, because nothing referenced them.</param>
/// <param name="Memory">Estimated GPU memory per category, computed in C# (<see cref="WebGpuRenderer.Memory"/>).</param>
/// <param name="GpuMs">
/// Mean GPU time per frame over the last measured frames (at most 32; the sum of their timed passes) in milliseconds, or null when
/// <see cref="WebGpuViewOptions.GpuTiming"/> is off, the device has no <c>timestamp-query</c> or nothing was measured yet.
/// </param>
/// <param name="Passes">Those frames' mean GPU time per pass kind, in kind order (empty when <paramref name="GpuMs"/> is null).</param>
/// <param name="Quality">The renderer's quality choices (<see cref="WebGpuRenderer.Quality"/>).</param>
/// <param name="RenderScale">The render targets' scale per axis against the canvas as it is (below 1 while dynamic resolution draws below the canvas resolution).</param>
/// <param name="PixelRatio">The canvas backing store's device pixels per CSS pixel, as the executor sized it (0: not reported).</param>
/// <param name="CanvasScale">
/// The canvas backing store's scale per axis against its full pixel ratio (below 1 while dynamic resolution has reduced the
/// canvas, see <see cref="DynamicResolution.MinPixelRatio"/>). The scene's resolution against the full canvas is
/// <paramref name="RenderScale"/> times this.
/// </param>
/// <param name="ShadowPasses">The last frame's shadow passes, drawn and reused (<see cref="SceneLighting.ShadowMapCaching"/>).</param>
/// <param name="SkyEnvironments">Environments generated from <see cref="SceneLighting.Sky"/> so far (0 without a sky).</param>
/// <param name="SkyGenerationMs">C# time of the last sky environment generation (model and map, before the upload), in milliseconds.</param>
/// <param name="SkyFrameMs">
/// C# time the sky takes per frame, generation steps included (part of <paramref name="CSharpMs"/>), smoothed over about ten
/// frames, in milliseconds.
/// </param>
/// <param name="GpuCulledInstances">
/// Instances in sets culled on the GPU (<see cref="WebGpuViewOptions.GpuCulling"/>), drawn or not; they are not part of
/// <paramref name="Instances"/>, which counts what C# culled.
/// </param>
/// <param name="Build">C# time of the packet build by stage (part of <paramref name="CSharpMs"/>).</param>
/// <param name="FrameMs">
/// C# time of a synchronous frame measured inside .NET (application callback, sky, sync and packet build), smoothed. What
/// <paramref name="CSharpMs"/> has beyond it is the call from JavaScript and the frames that took the asynchronous path.
/// </param>
/// <param name="AsyncFrames">Frames since the renderer was created that had to wait for something (an upload, an asynchronous callback).</param>
/// <param name="AsyncWaitMs">
/// Total time those frames took from giving up the synchronous path until their packet could be built, in milliseconds. Divide
/// the difference between two readings by that of <paramref name="AsyncFrames"/> for the average wait.
/// </param>
/// <param name="Rebuilds">Times the draw lists were rebuilt because nodes, meshes or materials changed.</param>
/// <param name="RebuildMs">Total C# time of those rebuilds, in milliseconds. A frame that waits only for uploads rebuilds before its wait starts.</param>
/// <param name="Wait">What <paramref name="AsyncWaitMs"/> was spent on, by stage.</param>
/// <param name="Rebuild">What <paramref name="RebuildMs"/> was spent on, by stage.</param>
/// <param name="ScanMs">C# time of searching an unchanged scene for changes, every frame, smoothed, in milliseconds.</param>
public sealed record WebGpuStats(string Adapter, int Draws, double Fps, int FrameBytes, int Instances = 0, double CSharpMs = 0, double EncodeMs = 0,
    int UpdatedObjects = 0, int Resident = 0, int Released = 0, GpuMemory? Memory = null, double? GpuMs = null, IReadOnlyList<PassTiming>? Passes = null,
    RenderQuality? Quality = null, float RenderScale = 1, double PixelRatio = 0, float CanvasScale = 1,
    ShadowPassCounts ShadowPasses = default, int SkyEnvironments = 0, double SkyGenerationMs = 0,
    long GpuCulledInstances = 0, double SkyFrameMs = 0, FrameBuildTimings Build = default,
    double FrameMs = 0, long AsyncFrames = 0, double AsyncWaitMs = 0, long Rebuilds = 0, double RebuildMs = 0,
    FrameWaitTimings Wait = default, FrameRebuildTimings Rebuild = default, double ScanMs = 0);

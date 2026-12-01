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
/// GPU time of the last measured frame (the sum of its timed passes) in milliseconds, or null when
/// <see cref="WebGpuViewOptions.GpuTiming"/> is off, the device has no <c>timestamp-query</c> or nothing was measured yet.
/// </param>
/// <param name="Passes">That frame's GPU time per pass kind, in kind order (empty when <paramref name="GpuMs"/> is null).</param>
/// <param name="Quality">The renderer's quality choices (<see cref="WebGpuRenderer.Quality"/>).</param>
/// <param name="RenderScale">The render scale per axis (below 1 while dynamic resolution draws below the canvas resolution).</param>
public sealed record WebGpuStats(string Adapter, int Draws, double Fps, int FrameBytes, int Instances = 0, double CSharpMs = 0, double EncodeMs = 0,
    int UpdatedObjects = 0, int Resident = 0, int Released = 0, GpuMemory? Memory = null, double? GpuMs = null, IReadOnlyList<PassTiming>? Passes = null,
    RenderQuality? Quality = null, float RenderScale = 1);

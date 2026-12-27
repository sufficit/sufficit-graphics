namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// What the frames that left the synchronous path waited for: total milliseconds per stage since the renderer was created.
/// The stages add up to <see cref="WebGpuStats.AsyncWaitMs"/>.
/// </summary>
/// <param name="Start">From giving up the synchronous path until the asynchronous one starts (a busy thread shows here).</param>
/// <param name="Callback">The application's frame callback.</param>
/// <param name="Environment">Uploading an environment map.</param>
/// <param name="Reload">Loading the scene again for a debug view.</param>
/// <param name="Textures">Decoding and creating textures.</param>
/// <param name="Materials">Creating materials.</param>
/// <param name="Meshes">Creating meshes and morph deltas.</param>
/// <param name="Pipelines">Creating render pipelines.</param>
/// <param name="Other">Everything else, such as searching the scene for changes and releases.</param>
public readonly record struct FrameWaitTimings(double Start, double Callback, double Environment, double Reload, double Textures,
    double Materials, double Meshes, double Pipelines, double Other);

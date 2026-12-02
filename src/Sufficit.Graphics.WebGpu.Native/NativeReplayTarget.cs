namespace Sufficit.Graphics.WebGpu.Native;

/// <summary>
/// Replays the records of a <see cref="FrameCapture"/> on a native executor, call for call, and reads back the last
/// frame. Releases are skipped, as the native renderer skips them (the objects go with the executor).
/// </summary>
internal sealed class NativeReplayTarget(NativeExecutor executor, int frames) : ICaptureTarget
{
    /// <summary>RGBA8 pixels of the last frame, once replayed.</summary>
    internal byte[] Pixels { get; private set; } = [];

    public void Texture(int id, byte[] data, string mime, bool srgb, int wrapS, int wrapT, bool nearest, int width, int height) =>
        executor.CreateTexture(id, data, mime, srgb, wrapS, wrapT, nearest, null, width, height);

    public void TextureUpdate(int id, byte[] data, string mime, int width, int height) => executor.UpdateTexture(id, data, mime, width, height);

    public void Material(int id, byte[] uniform, int[] textures) => executor.CreateMaterial(id, uniform, textures);

    public void Mesh(int id, byte[][] streams, byte[] indices, int indexCount) => executor.CreateMesh(id, streams, indices, indexCount);

    public void Morph(byte[] deltas) => executor.CreateMorph(deltas);

    public void Pipeline(int id, bool blend, bool cull, string topology, bool mask, bool overdraw, uint features) =>
        executor.CreatePipeline(id, blend, cull, topology, mask, null, overdraw, features);

    public void Release(int[] meshes, int[] materials, int[] textures) { }

    public void Clear() => executor.Clear();

    public void Environment(EnvironmentUpload upload) => executor.CreateEnvironment(upload);

    public void ClearEnvironment() => executor.ClearEnvironment();

    public void Frame(int index, int width, int height, bool full, byte[] packet)
    {
        executor.Resize(width, height);
        executor.Execute(packet, full);
        if (index == frames - 1) Pixels = executor.ReadOutput();
    }
}

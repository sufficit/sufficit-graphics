namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Receives the records of a <see cref="FrameCapture"/> in order: the executor calls the renderer made, with the same
/// arguments (see <see cref="FrameCaptureCommand"/>). The native replay implements it over the native executor.
/// </summary>
internal interface ICaptureTarget
{
    void Texture(int id, byte[] data, string mime, bool srgb, int wrapS, int wrapT, bool nearest, int width, int height);
    void TextureUpdate(int id, byte[] data, string mime, int width, int height);
    void Material(int id, byte[] uniform, int[] textures);
    void Mesh(int id, byte[][] streams, byte[] indices, int indexCount);
    void Morph(byte[] deltas);
    void Pipeline(int id, bool blend, bool cull, string topology, bool mask, bool overdraw, uint features);
    void Release(int[] meshes, int[] materials, int[] textures);
    void Clear();
    void Environment(EnvironmentUpload upload);
    void ClearEnvironment();
    void Frame(int index, int width, int height, bool full, byte[] packet);
}

namespace Sufficit.Graphics.WebGpu;

public sealed partial class FrameCapture
{
    // Counts frames and keeps the last size while a capture is checked.
    private sealed class Counter : ICaptureTarget
    {
        internal int Frames { get; private set; }
        internal (int Width, int Height) Size { get; private set; }

        public void Texture(int id, byte[] data, string mime, bool srgb, int wrapS, int wrapT, bool nearest, int width, int height) { }
        public void TextureUpdate(int id, byte[] data, string mime, int width, int height) { }
        public void Material(int id, byte[] uniform, int[] textures) { }
        public void Mesh(int id, byte[][] streams, byte[] indices, int indexCount) { }
        public void Morph(byte[] deltas) { }
        public void Pipeline(int id, bool blend, bool cull, string topology, bool mask, bool overdraw, uint features) { }
        public void Release(int[] meshes, int[] materials, int[] textures) { }
        public void Clear() { }
        public void Environment(EnvironmentUpload upload) { }
        public void ClearEnvironment() { }

        public void Frame(int index, int width, int height, bool full, byte[] packet)
        {
            Frames = index + 1;
            Size = (width, height);
        }
    }
}

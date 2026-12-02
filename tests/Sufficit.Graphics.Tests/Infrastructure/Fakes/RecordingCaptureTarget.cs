using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

/// <summary>Lists the records a <see cref="FrameCapture"/> replays, as "kind id" lines, and keeps the frame packets.</summary>
internal sealed class RecordingCaptureTarget : ICaptureTarget
{
    public List<string> Calls { get; } = [];
    public List<(int Width, int Height, bool Full, byte[] Packet)> Frames { get; } = [];
    public EnvironmentUpload? LastEnvironment { get; private set; }

    public void Texture(int id, byte[] data, string mime, bool srgb, int wrapS, int wrapT, bool nearest, int width, int height) => Calls.Add($"texture {id}");
    public void TextureUpdate(int id, byte[] data, string mime, int width, int height) => Calls.Add($"update {id} {width}x{height} {data.Length}");
    public void Material(int id, byte[] uniform, int[] textures) => Calls.Add($"material {id}");
    public void Mesh(int id, byte[][] streams, byte[] indices, int indexCount) => Calls.Add($"mesh {id} {streams.Length} {indexCount}");
    public void Morph(byte[] deltas) => Calls.Add($"morph {deltas.Length}");
    public void Pipeline(int id, bool blend, bool cull, string topology, bool mask, bool overdraw, uint features) => Calls.Add($"pipeline {id} {topology}");
    public void Release(int[] meshes, int[] materials, int[] textures) => Calls.Add($"release {meshes.Length} {materials.Length} {textures.Length}");
    public void Clear() => Calls.Add("clear");
    public void ClearEnvironment() => Calls.Add("clear environment");

    public void Environment(EnvironmentUpload upload)
    {
        Calls.Add("environment");
        LastEnvironment = upload;
    }

    public void Frame(int index, int width, int height, bool full, byte[] packet)
    {
        Calls.Add($"frame {index}");
        Frames.Add((width, height, full, packet));
    }
}

using System.Runtime.InteropServices;
using System.Text;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Writes a <see cref="FrameCapture"/> while a renderer records: first the state its executor already holds (the
/// environment and every uploaded resource, rebuilt from <see cref="GpuResources"/>), then each executor call the renderer
/// makes, then the packets of the next frames, the first of them with every object slot. A renderer holds a recorder only
/// while a capture is pending, so frames without one pay a null check.
/// </summary>
internal sealed class FrameRecorder
{
    private readonly MemoryStream _stream = new();
    private readonly BinaryWriter _writer;
    private readonly TaskCompletionSource<FrameCapture> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _remaining;
    private bool _full = true;

    /// <param name="frames">Frames to record.</param>
    /// <param name="sampleCount">MSAA samples of the recording executor.</param>
    /// <param name="shadowMapSize">Its cascade shadow map size.</param>
    /// <param name="source"><c>browser</c> or <c>native</c>.</param>
    /// <param name="adapter">The adapter name.</param>
    /// <param name="localShadowTaps">The local-shadow filter taps of its scene module (16 or 4).</param>
    /// <param name="halfPrecision">It compiled the half-precision scene module.</param>
    /// <param name="fogSteps">Fog integration steps per ray in the output module.</param>
    internal FrameRecorder(int frames, int sampleCount, int shadowMapSize, string source, string adapter, int localShadowTaps = 16, bool halfPrecision = false, int fogSteps = 32)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(frames, 1);
        _remaining = frames;
        _writer = new BinaryWriter(_stream, Encoding.UTF8, leaveOpen: true);
        _writer.Write(FrameCapture.Magic);
        _writer.Write(fogSteps == 32 ? 3 : FrameCapture.FormatVersion);
        _writer.Write(sampleCount);
        _writer.Write(shadowMapSize);
        _writer.Write(WgslShaders.LocalShadowTaps(localShadowTaps));
        _writer.Write((byte)(halfPrecision ? 1 : 0));
        if (fogSteps != 32) _writer.Write((byte)WgslShaders.ValidateFogSteps(fogSteps));
        _writer.Write(source);
        _writer.Write(adapter);
    }

    /// <summary>Completes with the capture after the last frame.</summary>
    internal Task<FrameCapture> Completion => _done.Task;

    /// <summary>True for the first recorded frame, which must carry every object slot (the replay starts without any).</summary>
    internal bool TakeFull()
    {
        var full = _full;
        _full = false;
        return full;
    }

    /// <summary>
    /// The state the executor holds when recording starts: a clear, the environment, and every resource below the upload
    /// cursors as the renderer sent it (textures through <see cref="TextureSizeLimit"/>).
    /// </summary>
    internal void Snapshot(GpuResources? resources, int textures, int materials, int meshes, int pipelines, EnvironmentUpload? environment, int maxTextureDimension)
    {
        Clear();
        if (environment is null) ClearEnvironment();
        else Environment(environment);
        if (resources is null) return;
        for (var i = 0; i < textures; i++)
        {
            if (resources.IsTextureReleased(i)) continue;
            var (texture, srgb) = (resources.Textures[i].Texture, resources.Textures[i].Srgb);
            var (data, mime, width, height) = TextureSizeLimit.Plan(i, texture.Image, srgb, maxTextureDimension, WebGpuDiagnosticSource.Native, out _);
            Texture(i, data.Span, mime, srgb, (int)texture.Sampler.WrapS, (int)texture.Sampler.WrapT,
                texture.Sampler.MagFilter == Assets.TextureFilter.Nearest, width, height);
        }
        for (var i = 0; i < materials; i++)
            if (!resources.IsMaterialReleased(i)) Material(i, resources.Materials[i].Uniform, resources.Materials[i].Textures);
        for (var i = 0; i < meshes; i++)
        {
            if (resources.IsMeshReleased(i)) continue;
            var s = resources.Streams(i);
            Mesh(i, [s.Positions, s.Normals, s.Uvs, s.Colors, s.Joints, s.Weights, s.Tangents], s.Indices, s.IndexCount);
        }
        if (meshes > 0) Morph(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(resources.MorphDeltas)));
        for (var i = 0; i < pipelines; i++)
        {
            var key = resources.Pipelines[i];
            Pipeline(i, key.Blend, key.Cull, key.Topology, key.Mask, resources.Geometry == DebugGeometry.Overdraw, (uint)key.Features);
        }
    }

    internal void Texture(int id, ReadOnlySpan<byte> data, string mime, bool srgb, int wrapS, int wrapT, bool nearest, int width, int height)
    {
        Command(FrameCaptureCommand.Texture);
        _writer.Write(id);
        Bytes(data);
        _writer.Write(mime);
        _writer.Write(srgb);
        _writer.Write(wrapS);
        _writer.Write(wrapT);
        _writer.Write(nearest);
        _writer.Write(width);
        _writer.Write(height);
    }

    internal void TextureUpdate(int id, ReadOnlySpan<byte> data, string mime, int width, int height)
    {
        Command(FrameCaptureCommand.TextureUpdate);
        _writer.Write(id);
        Bytes(data);
        _writer.Write(mime);
        _writer.Write(width);
        _writer.Write(height);
    }

    internal void Material(int id, ReadOnlySpan<byte> uniform, IReadOnlyList<int> textures)
    {
        Command(FrameCaptureCommand.Material);
        _writer.Write(id);
        Bytes(uniform);
        Ints(textures);
    }

    internal void Mesh(int id, IReadOnlyList<byte[]> streams, byte[] indices, int indexCount)
    {
        Command(FrameCaptureCommand.Mesh);
        _writer.Write(id);
        _writer.Write(streams.Count);
        foreach (var stream in streams) Bytes(stream);
        Bytes(indices);
        _writer.Write(indexCount);
    }

    internal void Morph(ReadOnlySpan<byte> deltas)
    {
        Command(FrameCaptureCommand.Morph);
        Bytes(deltas);
    }

    internal void Pipeline(int id, bool blend, bool cull, string topology, bool mask, bool overdraw, uint features)
    {
        Command(FrameCaptureCommand.Pipeline);
        _writer.Write(id);
        _writer.Write(blend);
        _writer.Write(cull);
        _writer.Write(topology);
        _writer.Write(mask);
        _writer.Write(overdraw);
        _writer.Write(features);
    }

    internal void Release(IReadOnlyList<int> meshes, IReadOnlyList<int> materials, IReadOnlyList<int> textures)
    {
        Command(FrameCaptureCommand.Release);
        Ints(meshes);
        Ints(materials);
        Ints(textures);
    }

    internal void Clear() => Command(FrameCaptureCommand.Clear);

    internal void Environment(EnvironmentUpload upload)
    {
        Command(FrameCaptureCommand.Environment);
        _writer.Write(upload.Width);
        _writer.Write(upload.Height);
        Bytes(upload.Equirect);
        _writer.Write(upload.BaseSize);
        _writer.Write(upload.SpecularSize);
        _writer.Write(upload.Roughness.Length);
        foreach (var roughness in upload.Roughness) _writer.Write(roughness);
        _writer.Write(upload.Samples);
        _writer.Write(upload.LutSize);
        Bytes(upload.Lut);
    }

    internal void ClearEnvironment() => Command(FrameCaptureCommand.ClearEnvironment);

    /// <summary>Records one frame's packet; true when it was the last one and <see cref="Completion"/> has the capture.</summary>
    internal bool Frame(int width, int height, bool full, ReadOnlySpan<byte> packet)
    {
        Command(FrameCaptureCommand.Frame);
        _writer.Write(width);
        _writer.Write(height);
        _writer.Write(full);
        Bytes(packet);
        if (--_remaining > 0) return false;
        Command(FrameCaptureCommand.End);
        _writer.Flush();
        try { _done.TrySetResult(FrameCapture.Read(_stream.ToArray())); }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException) { _done.TrySetException(e); }
        return true;
    }

    /// <summary>The renderer went away before the last frame.</summary>
    internal void Cancel() => _done.TrySetCanceled();

    private void Command(FrameCaptureCommand command) => _writer.Write((byte)command);

    private void Bytes(ReadOnlySpan<byte> data)
    {
        _writer.Write(data.Length);
        _writer.Write(data);
    }

    private void Ints(IReadOnlyList<int> values)
    {
        _writer.Write(values.Count);
        foreach (var value in values) _writer.Write(value);
    }
}

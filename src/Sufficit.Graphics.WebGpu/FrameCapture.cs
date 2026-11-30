using System.Text;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// A recorded frame sequence (<c>.sgcap</c>): everything an executor received to draw it, without the scene or the
/// application. Because C# decides everything and the executors only create GPU objects by id and replay packets, the
/// GPU resources (encoded textures, material blocks, vertex streams, pipelines, the prepared environment) plus the frame
/// packets reproduce the image exactly. Record one with <see cref="WebGpuRenderer.CaptureAsync"/> (or
/// <see cref="WebGpuRenderer.DownloadCaptureAsync"/>) in the browser or <c>NativeRenderer.CaptureAsync</c> on the
/// desktop, and replay it headless with <c>NativeRenderer.Replay</c> or <c>sufficit-graphics replay file.sgcap out.png</c>.
/// </summary>
/// <remarks>
/// <para>Format version 2, little-endian. Header: the 8 bytes <c>SGCAP\0\r\n</c>, int32 version, int32 sample count,
/// int32 shadow map size, then the source (<c>browser</c> or <c>native</c>) and the adapter as length-prefixed UTF-8
/// strings (.NET <c>BinaryWriter</c>: a 7-bit encoded length). Records follow, each a command byte and its fields in
/// the order of the executor call: 1 texture (id, data, MIME, sRGB, wrap S, wrap T, nearest, decode width and height), 2
/// material (id, uniform, texture ids), 3 mesh (id, stream count and streams, indices, index count), 4 morph deltas, 5
/// pipeline (id, blend, cull, topology, mask, overdraw, uint32 material shader features), 6 release (mesh, material and texture ids), 7 clear, 8
/// environment (width, height, equirect half floats, base and specular cube sizes, roughness per mip, samples, LUT size,
/// LUT), 9 clear environment, 10 frame (width, height, full, packet), and 0 ends the file. Byte arrays and arrays of
/// int32 or float are an int32 count followed by the items.</para>
/// <para>The packet keeps its own self-describing layout (<c>FrameBuilder.Build</c>), so a capture replays on the executor
/// that understands that packet version: a capture is a debugging artefact of one library version, not an archive.</para>
/// </remarks>
public sealed partial class FrameCapture
{
    /// <summary>The format version this library writes and reads.</summary>
    public const int FormatVersion = 2;

    /// <summary>The file extension, <c>.sgcap</c>.</summary>
    public const string FileExtension = ".sgcap";

    internal static ReadOnlySpan<byte> Magic => "SGCAP\0\r\n"u8;

    private readonly byte[] _data;
    private readonly int _records;

    private FrameCapture(byte[] data, int records, int sampleCount, int shadowMapSize, string source, string adapter)
    {
        (_data, _records, SampleCount, ShadowMapSize, Source, Adapter) = (data, records, sampleCount, shadowMapSize, source, adapter);
    }

    /// <summary>MSAA sample count of the recording renderer (1 or 4); a replay uses the same.</summary>
    public int SampleCount { get; }

    /// <summary>Cascade shadow map size of the recording renderer.</summary>
    public int ShadowMapSize { get; }

    /// <summary><c>browser</c> or <c>native</c>.</summary>
    public string Source { get; }

    /// <summary>The adapter the capture was recorded on.</summary>
    public string Adapter { get; }

    /// <summary>Recorded frames.</summary>
    public int Frames { get; private set; }

    /// <summary>Size of the last frame in pixels.</summary>
    public (int Width, int Height) LastFrameSize { get; private set; }

    /// <summary>Size of the file in bytes.</summary>
    public long Length => _data.Length;

    /// <summary>Reads and checks a capture.</summary>
    /// <exception cref="InvalidDataException">Not a capture, another format version, or a truncated file.</exception>
    public static FrameCapture Read(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        using var reader = new BinaryReader(new MemoryStream(data, writable: false), Encoding.UTF8);
        try
        {
            if (!reader.ReadBytes(Magic.Length).AsSpan().SequenceEqual(Magic)) throw new InvalidDataException("Not a Sufficit.Graphics frame capture (.sgcap).");
            var version = reader.ReadInt32();
            if (version != FormatVersion) throw new InvalidDataException($"Frame capture version {version} is not supported (this library reads version {FormatVersion}).");
            var (sampleCount, shadowMapSize, source, adapter) = (reader.ReadInt32(), reader.ReadInt32(), reader.ReadString(), reader.ReadString());
            var capture = new FrameCapture(data, (int)reader.BaseStream.Position, sampleCount, shadowMapSize, source, adapter);
            capture.Check();
            return capture;
        }
        catch (EndOfStreamException e) { throw new InvalidDataException("The frame capture is truncated.", e); }
    }

    /// <summary>Reads a capture file.</summary>
    public static FrameCapture Load(string path) => Read(File.ReadAllBytes(path));

    /// <summary>The file contents.</summary>
    public byte[] ToArray() => (byte[])_data.Clone();

    /// <summary>Writes the capture to <paramref name="path"/> (conventionally with <see cref="FileExtension"/>).</summary>
    public void Save(string path) => File.WriteAllBytes(path, _data);

    /// <inheritdoc />
    public override string ToString() => FormattableString.Invariant(
        $"{Frames} frame{(Frames == 1 ? "" : "s")} at {LastFrameSize.Width}×{LastFrameSize.Height} from {Source} ({Adapter}), {Length / 1024.0:0} KiB");
}

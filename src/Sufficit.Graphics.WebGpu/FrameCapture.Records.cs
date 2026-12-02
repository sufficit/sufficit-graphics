using System.Text;

namespace Sufficit.Graphics.WebGpu;

public sealed partial class FrameCapture
{
    // Walks every record once to validate the file and count its frames.
    private void Check()
    {
        var counter = new Counter();
        Replay(counter);
        (Frames, LastFrameSize) = (counter.Frames, counter.Size);
        if (counter.Frames == 0) throw new InvalidDataException("The frame capture has no frame.");
    }

    /// <summary>Sends every record to <paramref name="target"/>, in order.</summary>
    internal void Replay(ICaptureTarget target)
    {
        using var reader = new BinaryReader(new MemoryStream(_data, writable: false), Encoding.UTF8);
        reader.BaseStream.Position = _records;
        var frame = 0;
        try
        {
            while (true)
            {
                var command = (FrameCaptureCommand)reader.ReadByte();
                switch (command)
                {
                    case FrameCaptureCommand.End: return;
                    case FrameCaptureCommand.Texture:
                        target.Texture(reader.ReadInt32(), Bytes(reader), reader.ReadString(), reader.ReadBoolean(), reader.ReadInt32(), reader.ReadInt32(),
                            reader.ReadBoolean(), reader.ReadInt32(), reader.ReadInt32());
                        break;
                    case FrameCaptureCommand.TextureUpdate:
                        target.TextureUpdate(reader.ReadInt32(), Bytes(reader), reader.ReadString(), reader.ReadInt32(), reader.ReadInt32());
                        break;
                    case FrameCaptureCommand.Material: target.Material(reader.ReadInt32(), Bytes(reader), Ints(reader)); break;
                    case FrameCaptureCommand.Mesh:
                        var id = reader.ReadInt32();
                        var streams = new byte[reader.ReadInt32()][];
                        for (var i = 0; i < streams.Length; i++) streams[i] = Bytes(reader);
                        target.Mesh(id, streams, Bytes(reader), reader.ReadInt32());
                        break;
                    case FrameCaptureCommand.Morph: target.Morph(Bytes(reader)); break;
                    case FrameCaptureCommand.Pipeline:
                        target.Pipeline(reader.ReadInt32(), reader.ReadBoolean(), reader.ReadBoolean(), reader.ReadString(), reader.ReadBoolean(), reader.ReadBoolean(),
                            reader.ReadUInt32());
                        break;
                    case FrameCaptureCommand.Release: target.Release(Ints(reader), Ints(reader), Ints(reader)); break;
                    case FrameCaptureCommand.Clear: target.Clear(); break;
                    case FrameCaptureCommand.Environment: target.Environment(Environment(reader)); break;
                    case FrameCaptureCommand.ClearEnvironment: target.ClearEnvironment(); break;
                    case FrameCaptureCommand.Frame: target.Frame(frame++, reader.ReadInt32(), reader.ReadInt32(), reader.ReadBoolean(), Bytes(reader)); break;
                    default: throw new InvalidDataException($"Unknown frame capture record {(int)command} at byte {reader.BaseStream.Position - 1}.");
                }
            }
        }
        catch (EndOfStreamException e) { throw new InvalidDataException("The frame capture is truncated.", e); }
    }

    private static EnvironmentUpload Environment(BinaryReader reader)
    {
        var (width, height, equirect, baseSize, specularSize) = (reader.ReadInt32(), reader.ReadInt32(), Bytes(reader), reader.ReadInt32(), reader.ReadInt32());
        var roughness = new float[Count(reader, 4)];
        for (var i = 0; i < roughness.Length; i++) roughness[i] = reader.ReadSingle();
        // The irradiance is not recorded: the frame globals carry it.
        return new EnvironmentUpload(width, height, equirect, baseSize, specularSize, roughness, reader.ReadInt32(), reader.ReadInt32(), Bytes(reader), []);
    }

    private static byte[] Bytes(BinaryReader reader) => reader.ReadBytes(Count(reader, 1));

    private static int[] Ints(BinaryReader reader)
    {
        var values = new int[Count(reader, 4)];
        for (var i = 0; i < values.Length; i++) values[i] = reader.ReadInt32();
        return values;
    }

    // A count that cannot fit in what is left of the file is a corrupt capture, not an allocation to attempt.
    private static int Count(BinaryReader reader, int itemBytes)
    {
        var count = reader.ReadInt32();
        if (count < 0 || (long)count * itemBytes > reader.BaseStream.Length - reader.BaseStream.Position)
            throw new InvalidDataException($"Corrupt frame capture: a count of {count} at byte {reader.BaseStream.Position - 4}.");
        return count;
    }
}

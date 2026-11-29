// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
using System.Text;

namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>
/// Decodes a Draco triangular mesh (Draco <c>MeshDecoder</c>, <c>PointCloudDecoder</c>): header, optional metadata,
/// connectivity (sequential or edgebreaker) and the attribute decoders.
/// </summary>
internal sealed partial class MeshDecoder
{
    private const ushort MetadataFlag = 0x8000;
    private const int TriangularMesh = 1, SequentialMethod = 0, EdgebreakerMethod = 1;
    private readonly List<AttributesController> _controllers = [];
    private readonly Dictionary<int, int> _attributeToController = [];

    private MeshDecoder(DecoderBuffer buffer) => Buffer = buffer;

    public DecoderBuffer Buffer { get; private set; }
    public DracoMesh Mesh { get; } = new();

    /// <summary>The edgebreaker state; null for sequentially encoded meshes, which only support delta prediction.</summary>
    public EdgebreakerDecoder? Edgebreaker { get; private set; }

    public static DracoMesh Decode(byte[] data, int offset, int length)
    {
        var decoder = new MeshDecoder(new DecoderBuffer(data, offset, length));
        decoder.Run();
        return decoder.Mesh;
    }

    private void Run()
    {
        if (Buffer.Remaining < 11 || Encoding.ASCII.GetString(Buffer.ReadBytes(5)) != "DRACO")
            throw new DracoException("Not a Draco bitstream.");
        var major = Buffer.ReadByte();
        var minor = Buffer.ReadByte();
        var encoderType = Buffer.ReadByte();
        var method = Buffer.ReadByte();
        var flags = Buffer.ReadUInt16();
        if (encoderType != TriangularMesh)
            throw new DracoException(encoderType == 0 ? "Draco point clouds are not supported; only triangular meshes." : $"Unknown Draco geometry type {encoderType}.");
        if (major != 2 || minor != 2)
            throw new DracoException($"Draco bitstream {major}.{minor} is not supported; only 2.2 (Draco 1.1 and later encoders).");
        if ((flags & MetadataFlag) != 0) SkipGeometryMetadata();

        if (method == SequentialMethod) DecodeSequentialConnectivity();
        else if (method == EdgebreakerMethod)
        {
            Edgebreaker = new EdgebreakerDecoder(this);
            Edgebreaker.DecodeConnectivity();
        }
        else throw new DracoException($"Unknown Draco mesh encoding method {method}.");
        DecodeAttributes();
    }

    /// <summary>Continues the main buffer from another buffer's position (the end of the edgebreaker traversal data).</summary>
    public void ResumeFrom(DecoderBuffer buffer) => Buffer = buffer.Clone();

    private void DecodeAttributes()
    {
        int count = Buffer.ReadByte();
        for (var i = 0; i < count; i++)
            _controllers.Add(Edgebreaker is { } edgebreaker ? edgebreaker.CreateController(i) : new AttributesController(new LinearSequencer(Mesh.PointCount)));
        foreach (var controller in _controllers) controller.DecodeDescriptors(this, Buffer);
        for (var i = 0; i < _controllers.Count; i++)
            foreach (var id in _controllers[i].AttributeIds) _attributeToController[id] = i;
        foreach (var controller in _controllers) controller.DecodeAttributes(Buffer);
    }

    /// <summary>Attribute ids handled by an attribute decoder (controller).</summary>
    public IReadOnlyList<int> ControllerAttributes(int controller) =>
        controller >= 0 && controller < _controllers.Count ? _controllers[controller].AttributeIds : [];

    /// <summary>The integer (portable) form of an attribute, used as the parent of texture and normal predictions.</summary>
    public PointAttribute? PortableAttribute(int attributeId) =>
        attributeId >= 0 && _attributeToController.ContainsKey(attributeId) && Mesh.Attributes[attributeId].Portable is not null
            ? Mesh.Attributes[attributeId] : null;

    private void DecodeSequentialConnectivity()
    {
        var faces = Buffer.ReadVarUInt32();
        var points = Buffer.ReadVarUInt32();
        if (faces > uint.MaxValue / 3 || faces > (uint)Buffer.Remaining / 3) throw new DracoException("Face count exceeds the buffer.");
        if (points > int.MaxValue) throw new DracoException("Point count is too large.");
        var method = Buffer.ReadByte();
        var indices = new int[faces * 3];
        if (method == 0)
        {
            var symbols = new uint[indices.Length];
            SymbolDecoding.Decode(indices.Length, 1, Buffer, symbols);
            long last = 0;
            for (var i = 0; i < indices.Length; i++)
            {
                var encoded = symbols[i];
                long difference = encoded >> 1;
                if ((encoded & 1) != 0) difference = -difference;
                var value = last + difference;
                if (value < 0 || value >= points) throw new DracoException("Sequential index out of range.");
                indices[i] = (int)value;
                last = value;
            }
        }
        else
        {
            for (var i = 0; i < indices.Length; i++)
            {
                uint value = points < 256 ? Buffer.ReadByte()
                    : points < 1 << 16 ? Buffer.ReadUInt16()
                    : points < 1 << 21 ? Buffer.ReadVarUInt32()
                    : Buffer.ReadUInt32();
                if (value >= points) throw new DracoException("Sequential index out of range.");
                indices[i] = (int)value;
            }
        }
        Mesh.Faces = indices;
        Mesh.PointCount = (int)points;
    }

    private void SkipGeometryMetadata()
    {
        var attributeMetadata = Buffer.ReadVarUInt32();
        for (uint i = 0; i < attributeMetadata; i++)
        {
            Buffer.ReadVarUInt32(); // Attribute unique id.
            SkipMetadata(0);
        }
        SkipMetadata(0);
    }

    private void SkipMetadata(int level)
    {
        if (level > 1000) throw new DracoException("Draco metadata is nested too deeply.");
        var entries = Buffer.ReadVarUInt32();
        for (uint i = 0; i < entries; i++)
        {
            Buffer.ReadBytes(Buffer.ReadByte()); // Name.
            var size = Buffer.ReadVarUInt32();
            if (size == 0 || size > (uint)Buffer.Remaining) throw new DracoException("Invalid Draco metadata entry.");
            Buffer.Advance(size);
        }
        var children = Buffer.ReadVarUInt32();
        if (children > (uint)Buffer.Remaining) throw new DracoException("Invalid Draco metadata.");
        for (uint i = 0; i < children; i++)
        {
            Buffer.ReadBytes(Buffer.ReadByte());
            SkipMetadata(level + 1);
        }
    }
}

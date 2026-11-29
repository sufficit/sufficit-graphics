// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Standard edgebreaker symbol stream (Draco <c>MeshEdgebreakerTraversalDecoder</c>).</summary>
internal class EdgebreakerTraversal
{
    public const int TopologyC = 0, TopologyS = 1, TopologyL = 3, TopologyR = 5, TopologyE = 7, TopologyInvalid = 9;
    protected static readonly int[] SymbolToTopology = [TopologyC, TopologyS, TopologyL, TopologyR, TopologyE];

    private DecoderBuffer _buffer = null!;
    private DecoderBuffer _symbols = null!;
    private readonly RAnsBitDecoder _startFaces = new();
    private RAnsBitDecoder[] _seams = [];
    private int _attributeData;

    protected DecoderBuffer Buffer => _buffer;

    public virtual void Init(EdgebreakerDecoder decoder) => _buffer = decoder.Owner.Buffer.Clone();

    public virtual void SetEncodedVertexCount(int vertices) { }

    public void SetAttributeDataCount(int count) => _attributeData = count;

    /// <summary>Reads the stream headers; returns a buffer positioned after the traversal data.</summary>
    public virtual DecoderBuffer Start()
    {
        DecodeTraversalSymbols();
        DecodeStartFaces();
        DecodeAttributeSeams();
        return _buffer.Clone();
    }

    protected void DecodeTraversalSymbols()
    {
        _symbols = _buffer.Clone();
        var size = _symbols.StartBitDecoding(true);
        _buffer = _symbols.Clone();
        if (size > (ulong)_buffer.Remaining) throw new DracoException("Edgebreaker traversal exceeds the buffer.");
        _buffer.Advance((long)size);
    }

    protected void DecodeStartFaces() => _startFaces.Start(_buffer);

    protected void DecodeAttributeSeams()
    {
        _seams = new RAnsBitDecoder[_attributeData];
        for (var i = 0; i < _seams.Length; i++)
        {
            _seams[i] = new RAnsBitDecoder();
            _seams[i].Start(_buffer);
        }
    }

    public bool DecodeStartFaceConfiguration() => _startFaces.ReadBit();

    public virtual int DecodeSymbol()
    {
        var symbol = (int)_symbols.ReadBits(1);
        if (symbol == TopologyC) return symbol;
        return symbol | (int)_symbols.ReadBits(2) << 1;
    }

    public virtual void NewActiveCornerReached(int corner) { }

    public virtual void MergeVertices(int destination, int source) { }

    public bool DecodeAttributeSeam(int attribute) => _seams[attribute].ReadBit();
}

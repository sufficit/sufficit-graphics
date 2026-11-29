// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Valence-driven edgebreaker symbols with one context per vertex valence 2..7 (Draco <c>MeshEdgebreakerTraversalValenceDecoder</c>).</summary>
internal sealed class ValenceTraversal : EdgebreakerTraversal
{
    private const int MinValence = 2, MaxValence = 7;
    private CornerTable _table = null!;
    private int _vertices;
    private int[] _valences = [];
    private uint[][] _contextSymbols = [];
    private int[] _contextCounters = [];
    private int _lastSymbol = -1;
    private int _activeContext = -1;

    public override void Init(EdgebreakerDecoder decoder)
    {
        base.Init(decoder);
        _table = decoder.Table;
    }

    public override void SetEncodedVertexCount(int vertices) => _vertices = vertices;

    public override DecoderBuffer Start()
    {
        DecodeStartFaces();
        DecodeAttributeSeams();
        var output = Buffer.Clone();
        if (_vertices < 0) throw new DracoException("Negative vertex count.");
        _valences = new int[_vertices];
        _contextSymbols = new uint[MaxValence - MinValence + 1][];
        _contextCounters = new int[_contextSymbols.Length];
        for (var i = 0; i < _contextSymbols.Length; i++)
        {
            var count = output.ReadVarUInt32();
            if (count > (uint)_table.FaceCount) throw new DracoException("Valence context exceeds the face count.");
            _contextSymbols[i] = new uint[count];
            if (count == 0) continue;
            SymbolDecoding.Decode((int)count, 1, output, _contextSymbols[i]);
            _contextCounters[i] = (int)count;
        }
        return output;
    }

    public override int DecodeSymbol()
    {
        if (_activeContext < 0) return _lastSymbol = TopologyE;
        var counter = --_contextCounters[_activeContext];
        if (counter < 0) return TopologyInvalid;
        var id = _contextSymbols[_activeContext][counter];
        if (id > 4) return TopologyInvalid;
        return _lastSymbol = SymbolToTopology[id];
    }

    public override void NewActiveCornerReached(int corner)
    {
        var next = _table.Next(corner);
        var previous = _table.Previous(corner);
        switch (_lastSymbol)
        {
            case TopologyC:
            case TopologyS:
                _valences[_table.Vertex(next)] += 1;
                _valences[_table.Vertex(previous)] += 1;
                break;
            case TopologyR:
                _valences[_table.Vertex(corner)] += 1;
                _valences[_table.Vertex(next)] += 1;
                _valences[_table.Vertex(previous)] += 2;
                break;
            case TopologyL:
                _valences[_table.Vertex(corner)] += 1;
                _valences[_table.Vertex(next)] += 2;
                _valences[_table.Vertex(previous)] += 1;
                break;
            case TopologyE:
                _valences[_table.Vertex(corner)] += 2;
                _valences[_table.Vertex(next)] += 2;
                _valences[_table.Vertex(previous)] += 2;
                break;
        }
        _activeContext = Math.Clamp(_valences[_table.Vertex(next)], MinValence, MaxValence) - MinValence;
    }

    public override void MergeVertices(int destination, int source) => _valences[destination] += _valences[source];
}

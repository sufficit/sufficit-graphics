// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Edgebreaker connectivity and the attribute traversals that follow it (Draco <c>MeshEdgebreakerDecoderImpl</c>).</summary>
internal sealed partial class EdgebreakerDecoder
{
    private const int StandardTraversal = 0, ValenceTraversalType = 2;
    private const int VertexAttribute = 0;
    private const int DepthFirst = 0, PredictionDegree = 1;
    private readonly List<TopologySplit> _topologySplits = [];
    private readonly List<EdgebreakerAttributeData> _attributeData = [];
    private EdgebreakerTraversal _traversal = null!;
    private bool[] _isVertexHole = [];
    private int _positionController = -1;

    public EdgebreakerDecoder(MeshDecoder owner) => Owner = owner;

    public MeshDecoder Owner { get; }
    public CornerTable Table { get; private set; } = null!;
    public EncodingData PositionEncoding { get; } = new();

    /// <summary>Creates attribute decoder <paramref name="controller"/> with its traversal sequencer.</summary>
    public AttributesController CreateController(int controller)
    {
        var buffer = Owner.Buffer;
        int dataId = buffer.ReadSByte();
        var decoderType = buffer.ReadByte();
        if (dataId >= 0)
        {
            if (dataId >= _attributeData.Count) throw new DracoException("Unexpected edgebreaker attribute data.");
            if (_attributeData[dataId].DecoderId >= 0) throw new DracoException("Edgebreaker attribute data used twice.");
            _attributeData[dataId].DecoderId = controller;
        }
        else
        {
            if (_positionController >= 0) throw new DracoException("Two attribute decoders use the position connectivity.");
            _positionController = controller;
        }
        var traversal = buffer.ReadByte();
        if (traversal > PredictionDegree) throw new DracoException($"Unknown mesh traversal method {traversal}.");

        var mesh = Owner.Mesh;
        TraversalSequencer sequencer;
        if (decoderType == VertexAttribute)
        {
            EncodingData encoding;
            if (dataId < 0) encoding = PositionEncoding;
            else
            {
                encoding = _attributeData[dataId].Encoding;
                _attributeData[dataId].ConnectivityUsed = false;
            }
            Traverser traverser = traversal == PredictionDegree
                ? new MaxDegreeTraverser(Table, mesh, encoding)
                : new DepthFirstTraverser(Table, mesh, encoding);
            sequencer = new TraversalSequencer(mesh, encoding, traverser);
        }
        else
        {
            if (traversal != DepthFirst) throw new DracoException("Corner attributes support only the depth-first traversal.");
            if (dataId < 0) throw new DracoException("Corner attributes need attribute connectivity data.");
            var data = _attributeData[dataId];
            sequencer = new TraversalSequencer(mesh, data.Encoding, new DepthFirstTraverser(data.Connectivity!, mesh, data.Encoding));
        }
        return new AttributesController(sequencer);
    }

    /// <summary>Connectivity used by an attribute's prediction: its own seams, or null for the mesh table.</summary>
    public ICornerTable? AttributeCornerTable(int attributeId)
    {
        foreach (var data in _attributeData)
            if (Owner.ControllerAttributes(data.DecoderId).Contains(attributeId))
                return data.ConnectivityUsed ? data.Connectivity : null;
        return null;
    }

    /// <summary>Traversal order of an attribute; attributes without their own data use the position order.</summary>
    public EncodingData AttributeEncoding(int attributeId)
    {
        foreach (var data in _attributeData)
            if (Owner.ControllerAttributes(data.DecoderId).Contains(attributeId)) return data.Encoding;
        return PositionEncoding;
    }

    public void DecodeConnectivity()
    {
        var buffer = Owner.Buffer;
        var traversalType = buffer.ReadByte();
        _traversal = traversalType switch
        {
            StandardTraversal => new EdgebreakerTraversal(),
            ValenceTraversalType => new ValenceTraversal(),
            1 => throw new DracoException("The deprecated predictive edgebreaker traversal is not supported."),
            _ => throw new DracoException($"Unknown edgebreaker traversal {traversalType}.")
        };

        var encodedVertices = buffer.ReadVarUInt32();
        var faces = buffer.ReadVarUInt32();
        if (faces > int.MaxValue / 3) throw new DracoException("Too many faces.");
        if (encodedVertices > faces * 3) throw new DracoException("More vertices than corners.");
        var minFaceEdges = 3 * faces / 2;
        var maxVertexEdges = (ulong)encodedVertices * (encodedVertices - 1) / 2;
        if (encodedVertices == 0 && faces > 0 || maxVertexEdges < minFaceEdges) throw new DracoException("Inconsistent edgebreaker vertex and face counts.");
        int attributeDataCount = buffer.ReadByte();
        var symbols = buffer.ReadVarUInt32();
        if (faces < symbols) throw new DracoException("More edgebreaker symbols than faces.");
        if (faces > symbols + symbols / 3) throw new DracoException("Too many faces for the edgebreaker symbols.");
        var splitSymbols = buffer.ReadVarUInt32();
        if (splitSymbols > symbols) throw new DracoException("More split symbols than symbols.");

        for (var i = 0; i < attributeDataCount; i++) _attributeData.Add(new EdgebreakerAttributeData());
        var vertexCapacity = (int)(encodedVertices + splitSymbols);
        Table = new CornerTable((int)faces, vertexCapacity);
        _isVertexHole = new bool[vertexCapacity];
        Array.Fill(_isVertexHole, true);

        DecodeTopologySplits(buffer, (int)faces);
        _traversal.Init(this);
        _traversal.SetEncodedVertexCount(vertexCapacity);
        _traversal.SetAttributeDataCount(attributeDataCount);
        var traversalEnd = _traversal.Start();
        var connectivityVertices = DecodeConnectivity((int)symbols);
        Owner.ResumeFrom(traversalEnd);

        if (_attributeData.Count > 0)
            for (var c = 0; c < Table.CornerCount; c += 3) DecodeAttributeSeams(c);
        foreach (var data in _attributeData)
        {
            data.Connectivity = new AttributeCornerTable(Table);
            foreach (var corner in data.SeamCorners) data.Connectivity.AddSeamEdge(corner);
            data.Connectivity.RecomputeVertices();
        }
        PositionEncoding.Init(Table.VertexCount);
        foreach (var data in _attributeData) data.Encoding.Init(Math.Max(data.Connectivity!.VertexCount, Table.VertexCount));
        AssignPointsToCorners(connectivityVertices);
    }

    private void DecodeTopologySplits(DecoderBuffer buffer, int faces)
    {
        var splits = buffer.ReadVarUInt32();
        if (splits == 0) return;
        if (splits > (uint)faces) throw new DracoException("More topology splits than faces.");
        uint lastSource = 0;
        for (uint i = 0; i < splits; i++)
        {
            var source = buffer.ReadVarUInt32() + lastSource;
            var delta = buffer.ReadVarUInt32();
            if (delta > source) throw new DracoException("Invalid topology split.");
            _topologySplits.Add(new TopologySplit { SourceSymbol = (int)source, SplitSymbol = (int)(source - delta) });
            lastSource = source;
        }
        buffer.StartBitDecoding(false);
        for (var i = 0; i < _topologySplits.Count; i++)
            _topologySplits[i] = _topologySplits[i] with { SourceEdge = (int)(buffer.ReadBits(1) & 1) };
        buffer.EndBitDecoding();
    }

    private void DecodeAttributeSeams(int corner)
    {
        Span<int> corners = [corner, Table.Next(corner), Table.Previous(corner)];
        var face = corner / 3;
        foreach (var c in corners)
        {
            var opposite = Table.Opposite(c);
            if (opposite < 0)
            {
                foreach (var data in _attributeData) data.SeamCorners.Add(c);
                continue;
            }
            if (opposite / 3 < face) continue;
            for (var i = 0; i < _attributeData.Count; i++)
                if (_traversal.DecodeAttributeSeam(i)) _attributeData[i].SeamCorners.Add(c);
        }
    }

    private bool IsTopologySplit(int encoderSymbol, out int edge, out int encoderSplitSymbol)
    {
        edge = 0;
        encoderSplitSymbol = -1;
        if (_topologySplits.Count == 0) return false;
        var last = _topologySplits[^1];
        if (last.SourceSymbol > encoderSymbol) return true; // Reports an error through the negative split symbol.
        if (last.SourceSymbol != encoderSymbol) return false;
        edge = last.SourceEdge;
        encoderSplitSymbol = last.SplitSymbol;
        _topologySplits.RemoveAt(_topologySplits.Count - 1);
        return true;
    }
}

/// <summary>A split event: the symbol where the encoder split the active boundary and the edge it continued on.</summary>
internal record struct TopologySplit(int SourceSymbol, int SplitSymbol, int SourceEdge);

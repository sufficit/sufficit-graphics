namespace Sufficit.Graphics.Formats.Gltf;

public static partial class MeshoptDecoder
{
    /// <summary>
    /// Decodes a triangle list (mode <c>TRIANGLES</c>): one code byte per triangle that reuses recent edges and vertices,
    /// with explicit indices only where the pattern breaks.
    /// </summary>
    /// <param name="source">Compressed bytes of the buffer view.</param>
    /// <param name="count">Number of indices, a multiple of 3.</param>
    /// <param name="indexSize">Bytes per index: 2 or 4.</param>
    /// <param name="destination">Receives <c>count * indexSize</c> bytes, little endian.</param>
    public static void DecodeTriangles(ReadOnlySpan<byte> source, int count, int indexSize, Span<byte> destination)
    {
        CheckIndexOutput(count, indexSize, destination);
        if (count % 3 != 0) throw new GltfException("Meshopt triangle count is not a multiple of 3.");
        var triangles = count / 3;
        if (source.Length < 1 + triangles + TriangleTail) throw new GltfException("Meshopt triangle stream is truncated.");
        if (source[0] != TriangleHeader) throw new GltfException($"Meshopt triangle stream has header 0x{source[0]:x2}; only version 1 (0xe1) is supported.");

        // Layout: header, one code per triangle, extra data, 16-byte lookup table.
        var end = source.Length - TriangleTail;
        var table = source.Slice(end, TriangleTail);
        var data = 1 + triangles;
        // FIFOs of the last 16 edges and vertices; entry 0 is the most recent one.
        Span<uint> edges = stackalloc uint[32];
        Span<uint> vertices = stackalloc uint[16];
        edges.Clear();
        vertices.Clear();
        int edgeHead = 0, vertexHead = 0;
        uint next = 0, last = 0;
        for (var t = 0; t < triangles; t++)
        {
            int code = source[1 + t];
            uint a, b, c;
            if (code < 0xf0)
            {
                // A recent edge plus one vertex.
                var edge = (edgeHead - 1 - (code >> 4) & 15) * 2;
                (a, b) = (edges[edge], edges[edge + 1]);
                var third = code & 15;
                var fresh = true;
                if (third == 0) c = next++;
                else if (third < 13) { c = vertices[vertexHead - 1 - third & 15]; fresh = false; }
                else if (third < 15) c = last = third == 13 ? last - 1 : last + 1;
                else c = last = ReadIndex(source, ref data, end, last);
                if (fresh) Push(vertices, ref vertexHead, c);
                Push(edges, ref edgeHead, c, b);
                Push(edges, ref edgeHead, a, c);
            }
            else
            {
                // Three vertices: each one new, recent or explicit. FIFO reads see the state before this triangle.
                int first, second, third;
                if (code < 0xfe)
                {
                    var aux = table[code & 15];
                    (first, second, third) = (0, aux >> 4, aux & 15);
                }
                else
                {
                    if (data >= end) throw new GltfException("Meshopt triangle stream is truncated.");
                    var aux = source[data++];
                    // A zero byte restarts the sequence of new vertices (concatenated streams).
                    if (aux == 0) next = 0;
                    (first, second, third) = (code == 0xfe ? 0 : 15, aux >> 4, aux & 15);
                }
                a = first == 0 ? next++ : 0;
                b = second == 0 ? next++ : vertices[vertexHead - second & 15];
                c = third == 0 ? next++ : vertices[vertexHead - third & 15];
                if (first == 15) a = last = ReadIndex(source, ref data, end, last);
                if (second == 15) b = last = ReadIndex(source, ref data, end, last);
                if (third == 15) c = last = ReadIndex(source, ref data, end, last);
                Push(vertices, ref vertexHead, a);
                if (second is 0 or 15) Push(vertices, ref vertexHead, b);
                if (third is 0 or 15) Push(vertices, ref vertexHead, c);
                Push(edges, ref edgeHead, b, a);
                Push(edges, ref edgeHead, c, b);
                Push(edges, ref edgeHead, a, c);
            }
            WriteIndex(destination, t * 3, indexSize, a);
            WriteIndex(destination, t * 3 + 1, indexSize, b);
            WriteIndex(destination, t * 3 + 2, indexSize, c);
        }
        if (data != end) throw new GltfException("Meshopt triangle stream has bytes left after the last triangle.");
    }

    // Explicit index: a zigzag delta from the last explicit one.
    private static uint ReadIndex(ReadOnlySpan<byte> source, ref int position, int end, uint last)
    {
        var v = ReadVarint(source, ref position, end);
        return last + ((v & 1) != 0 ? ~(v >> 1) : v >> 1);
    }

    private static void Push(Span<uint> vertices, ref int head, uint vertex)
    {
        vertices[head] = vertex;
        head = head + 1 & 15;
    }

    private static void Push(Span<uint> edges, ref int head, uint a, uint b)
    {
        (edges[head * 2], edges[head * 2 + 1]) = (a, b);
        head = head + 1 & 15;
    }
}

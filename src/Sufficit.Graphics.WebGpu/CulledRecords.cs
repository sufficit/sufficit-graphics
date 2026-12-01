using System.Numerics;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// The world matrices of one node's instances in the shared records buffer of the GPU culling pass (<see cref="GpuInstanceSets"/>):
/// <see cref="GpuInstanceSets.RecordWords"/> floats per instance, uploaded in runs over a few frames and again when the node
/// or its instances move.
/// </summary>
internal sealed class CulledRecords(Node node, int nodeIndex)
{
    internal Node Node { get; } = node;

    /// <summary>Index of <see cref="Node"/> in the flattened node arrays.</summary>
    internal int NodeIndex { get; } = nodeIndex;

    /// <summary>First record in the shared buffer.</summary>
    internal int Offset { get; set; }

    /// <summary>Records uploaded so far (the culling pass reads only these).</summary>
    internal int Uploaded { get; set; }

    /// <summary>Next record to upload; equal to the instance count when the upload is complete.</summary>
    internal int Cursor { get; set; }

    /// <summary>The instances' version and the node's world matrix the records were computed from.</summary>
    internal int Version { get; set; } = -1;
    internal int VisibilityVersion { get; set; } = -1;
    internal Matrix4x4 World { get; set; }
}

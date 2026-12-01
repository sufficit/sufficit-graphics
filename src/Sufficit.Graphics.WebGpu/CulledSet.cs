using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// The instances of one primitive of a node that the GPU culls (<see cref="GpuInstanceSets"/>), at most
/// <see cref="GpuInstanceSets.MaxPerSet"/> of them from <see cref="First"/> on: one main list and, for shadow casters, one
/// shadow list per frame, each drawn with one indirect draw.
/// </summary>
internal sealed class CulledSet
{
    internal CulledSet(CulledRecords records, MeshPrimitive primitive, int first, int count, int slot)
        => (Records, Primitive, First, Count, Slot) = (records, primitive, first, count, slot);

    internal CulledRecords Records { get; }
    internal MeshPrimitive Primitive { get; }
    /// <summary>First instance of the node in this set (sets hold at most <see cref="GpuInstanceSets.MaxPerSet"/>).</summary>
    internal int First { get; }
    internal int Count { get; }
    /// <summary>Object slot: wind, skinning and morph words of every instance (the model comes from the records).</summary>
    internal int Slot { get; }

    internal int Pipeline { get; set; }
    internal int Mesh { get; set; }
    internal int Material { get; set; }
    /// <summary>Masked material id of the shadow pipeline, -1 for solid casters.</summary>
    internal int ShadowKey { get; set; }
    internal bool Casts { get; set; }
    internal uint IndexCount { get; set; }
    /// <summary>The primitive's bounds (culling sphere) and the node mesh's bounds (the plant the wind bends).</summary>
    internal BoundingBox Local { get; set; }
    internal BoundingBox Plant { get; set; }
    /// <summary>Wind: the plant's bend response and this primitive's own flutter.</summary>
    internal float Response { get; set; }
    internal float Flutter { get; set; }

    /// <summary>Indirect argument records of the main and shadow lists this frame.</summary>
    internal int MainArgs { get; set; }
    internal int ShadowArgs { get; set; } = -1;
}

namespace Sufficit.Graphics;

/// <summary>Where a renderer culls the instances of a node (<see cref="NodeInstances.Culling"/>).</summary>
public enum InstanceCulling
{
    /// <summary>
    /// The renderer decides: large sets (vegetation, scattered props) on the GPU when the device can, small sets on the
    /// CPU, where each instance joins the existing batching and shadow passes.
    /// </summary>
    Automatic,
    /// <summary>On the CPU: one draw item per instance, culled and batched in C# every frame.</summary>
    Cpu,
    /// <summary>On the GPU when the device can (a compute pass writes the visible instances and indirect draw arguments).</summary>
    Gpu,
}

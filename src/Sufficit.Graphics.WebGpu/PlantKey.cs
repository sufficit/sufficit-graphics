using System.Runtime.CompilerServices;

namespace Sufficit.Graphics.WebGpu;

/// <summary>Compares (root node, instance) keys by node identity, without boxing.</summary>
internal sealed class PlantKey : IEqualityComparer<(Node Root, int Instance)>
{
    internal static readonly PlantKey Instance = new();

    public bool Equals((Node Root, int Instance) x, (Node Root, int Instance) y) => ReferenceEquals(x.Root, y.Root) && x.Instance == y.Instance;

    public int GetHashCode((Node Root, int Instance) key) => RuntimeHelpers.GetHashCode(key.Root) * 31 + key.Instance;
}

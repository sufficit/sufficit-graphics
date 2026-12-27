namespace Sufficit.Graphics.Tests;

/// <summary>
/// An executor whose device can be replaced: it records which materials and meshes each device received, and holds the
/// first material until <see cref="Release"/>, so a loss can arrive in the middle of an upload.
/// </summary>
internal sealed class LosingExecutorChannel : FakeExecutorChannel
{
    private readonly TaskCompletionSource _first = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _held;

    // Only awaited calls can be held.
    internal LosingExecutorChannel() => Synchronous = false;

    internal List<(HashSet<int> Materials, HashSet<int> Meshes)> Devices { get; } = [([], [])];

    /// <summary>Runs while a new device is being created (after it exists, before C# hears about it).</summary>
    internal Action<int>? Recovering { get; set; }

    internal void Release() => _first.TrySetResult();

    internal override ValueTask CreateMaterialAsync(int id, byte[] uniform, int[] textures, string? label)
    {
        Devices[^1].Materials.Add(id);
        if (_held) return default;
        _held = true;
        return new(_first.Task);
    }

    internal override ValueTask CreateMeshAsync(int id, byte[] positions, byte[] normals, byte[] uvs, byte[] colors, byte[] joints, byte[] weights,
        byte[] tangents, byte[] indices, int indexCount, string? label)
    {
        Devices[^1].Meshes.Add(id);
        return default;
    }

    internal override ValueTask RecoverAsync()
    {
        Devices.Add(([], []));
        Recovering?.Invoke(Devices.Count - 1);
        return default;
    }
}

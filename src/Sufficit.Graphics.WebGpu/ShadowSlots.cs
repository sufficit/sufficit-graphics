namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Keeps each shadowed light in the map layer it had last frame (C25). The budgets pick the strongest lights by a score
/// that follows the camera, so their order can change while the same lights stay chosen; ordered by score, two lights
/// would swap layers and both maps would be drawn again. Here a light chosen again keeps its slot when that slot still
/// exists, and new lights fill the free slots strongest first. The first frame (no history) is in score order.
/// </summary>
internal sealed class ShadowSlots(int capacity)
{
    private readonly List<Node> _previous = [];
    private readonly int[] _order = new int[capacity];
    private readonly bool[] _placed = new bool[capacity];

    /// <summary>
    /// The slot order of the first <paramref name="count"/> candidates (strongest first): element s is the candidate that
    /// takes slot s. Remembers the lights in slot order for the next frame. The array is reused by the next call.
    /// </summary>
    internal ReadOnlySpan<int> Assign(List<(int Index, float Score)> candidates, int count, List<Node> lights)
    {
        var order = _order.AsSpan(0, count);
        var placed = _placed.AsSpan(0, count);
        order.Fill(-1);
        placed.Clear();
        for (var c = 0; c < count; c++)
        {
            var slot = _previous.IndexOf(lights[candidates[c].Index]);
            if (slot < 0 || slot >= count || order[slot] >= 0) continue;
            order[slot] = c;
            placed[c] = true;
        }
        var free = 0;
        for (var c = 0; c < count; c++)
        {
            if (placed[c]) continue;
            while (order[free] >= 0) free++;
            order[free] = c;
        }
        _previous.Clear();
        for (var s = 0; s < count; s++) _previous.Add(lights[candidates[order[s]].Index]);
        return order;
    }
}

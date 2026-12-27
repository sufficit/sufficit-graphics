using System.Numerics;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Wind of the plants. A plant bends as one: every part of the same root (and instance) shares the base height, the total
/// height and the strongest response of its windy parts. The plants are kept between frames and found again only when a windy
/// part appears, disappears, changes bounds or changes response.
/// </summary>
internal sealed class PlantWind
{
    // Plants by root and instance: each instance of an instanced plant bends from its own base.
    private readonly Dictionary<(Node Root, int Instance), (float Base, float Top, float Response)> _plants = new(PlantKey.Instance);
    // The windy parts the plants were found from, in the order of the frame.
    private readonly List<(DrawItem Item, Vector3 Min, Vector3 Max, float Response)> _windy = [];

    /// <summary>Changes every time the plants are found again; a part holds the version its wind was read from.</summary>
    internal int Version { get; private set; } = 1;

    /// <summary>Gives every part of the frame the wind of its plant, or none.</summary>
    internal void Assign(List<DrawItem> items)
    {
        if (!Current(items)) Find(items);
        foreach (var item in items)
        {
            if (item.WindVersion == Version) continue;
            item.WindVersion = Version;
            item.Wind = _plants.TryGetValue((item.Root, item.Instance), out var plant)
                ? new Vector4(plant.Response, plant.Base, Math.Max(.01f, plant.Top - plant.Base), Response(item))
                : default;
        }
    }

    private static float Response(DrawItem item) => item.Primitive.Material?.WindResponse ?? 0;

    // True when the windy parts are the ones the plants were found from. Parts that do not bend are not compared: a
    // character walking by leaves the plants as they are.
    private bool Current(List<DrawItem> items)
    {
        var next = 0;
        foreach (var item in items)
        {
            var response = Response(item);
            if (response <= 0) continue;
            if (next == _windy.Count) return false;
            var (known, min, max, knownResponse) = _windy[next++];
            if (!ReferenceEquals(known, item) || knownResponse != response || min != item.Bounds.Min || max != item.Bounds.Max) return false;
        }
        return next == _windy.Count;
    }

    private void Find(List<DrawItem> items)
    {
        Version++;
        _plants.Clear();
        _windy.Clear();
        foreach (var item in items)
        {
            var response = Response(item);
            if (response <= 0) continue;
            var bounds = item.Bounds;
            _windy.Add((item, bounds.Min, bounds.Max, response));
            var key = (item.Root, item.Instance);
            _plants[key] = _plants.TryGetValue(key, out var p)
                ? (Math.Min(p.Base, bounds.Min.Y), Math.Max(p.Top, bounds.Max.Y), Math.Max(p.Response, response))
                : (bounds.Min.Y, bounds.Max.Y, response);
        }
    }
}

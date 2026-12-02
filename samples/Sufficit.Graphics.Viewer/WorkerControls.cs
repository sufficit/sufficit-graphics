using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Sufficit.Graphics.Viewer;

/// <summary>
/// The bar's controls of a scene that renders in the worker (<c>worker=1</c>): the worker writes them after each load or
/// change (<see cref="Write"/>) and the page's <c>WorkerView</c> shows them (<see cref="Parse"/>). JSON without reflection,
/// for trimmed WebAssembly builds.
/// </summary>
internal sealed record WorkerControls(bool Balance, string Profile, IReadOnlyList<string> Clips, int Clip, bool Paused, string Speed,
    IReadOnlyList<string> Variants, int Variant)
{
    /// <summary>No scene yet: no controls.</summary>
    public static readonly WorkerControls None = new(false, "normal", [], 0, false, "1", [], -1);

    /// <summary>The controls of the session's scene.</summary>
    public static WorkerControls Of(ViewerSession session)
    {
        var scene = session.Scene;
        var clips = new List<string>();
        if (scene is not null)
            for (var i = 0; i < scene.Animations.Count; i++) clips.Add(scene.Animations[i].Name ?? $"clip {i}");
        return new(session.Demo is not null, session.ProfileName, clips, session.ClipIndex, session.Player.Paused,
            session.Player.Speed.ToString(CultureInfo.InvariantCulture), scene is null ? [] : [.. scene.MaterialVariants], session.VariantIndex);
    }

    /// <summary>The controls as JSON.</summary>
    public string Write()
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            json.WriteBoolean("balance", Balance);
            json.WriteString("profile", Profile);
            Strings(json, "clips", Clips);
            json.WriteNumber("clip", Clip);
            json.WriteBoolean("paused", Paused);
            json.WriteString("speed", Speed);
            Strings(json, "variants", Variants);
            json.WriteNumber("variant", Variant);
            json.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Reads controls written by <see cref="Write"/>.</summary>
    public static WorkerControls Parse(string text)
    {
        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        static List<string> List(JsonElement array)
        {
            var list = new List<string>();
            foreach (var item in array.EnumerateArray()) list.Add(item.GetString() ?? "");
            return list;
        }
        return new(root.GetProperty("balance").GetBoolean(), root.GetProperty("profile").GetString() ?? "normal",
            List(root.GetProperty("clips")), root.GetProperty("clip").GetInt32(), root.GetProperty("paused").GetBoolean(),
            root.GetProperty("speed").GetString() ?? "1", List(root.GetProperty("variants")), root.GetProperty("variant").GetInt32());
    }

    private static void Strings(Utf8JsonWriter json, string name, IReadOnlyList<string> values)
    {
        json.WriteStartArray(name);
        foreach (var value in values) json.WriteStringValue(value);
        json.WriteEndArray();
    }
}

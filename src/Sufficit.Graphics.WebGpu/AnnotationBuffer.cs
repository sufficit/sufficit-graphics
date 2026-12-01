using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// The annotation placements as the executors and hosts read them, the contract shared by the main-thread overlay of
/// <see cref="WebGpuView"/> and the page of a renderer in a worker (<see cref="WebGpuRenderer.SendAnnotations"/>): the
/// count n, then x and y (0..1 from the top left of the canvas), depth and <see cref="AnnotationVisibility"/> per
/// annotation (<see cref="Words"/> each), then the list's version (<see cref="Version"/>) at word 1 + 4n. The buffer is
/// reused between frames, so steady frames allocate nothing.
/// </summary>
internal sealed class AnnotationBuffer
{
    /// <summary>Words per annotation: x, y, depth, visibility.</summary>
    internal const int Words = 4;

    private double[] _buffer = [0, 0];

    /// <summary>Projects the scene's annotations with the camera and packs them (only the count and version without annotations).</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal ArraySegment<double> Layout(AnnotationLayout layout, Scene? scene, Matrix4x4 view, Matrix4x4 projection)
    {
        var version = Version(scene);
        if (scene is not { Annotations.Count: > 0 })
        {
            (_buffer[0], _buffer[1]) = (0, version);
            return new ArraySegment<double>(_buffer, 0, 2);
        }
        var placements = layout.Update(scene, view, projection);
        var words = 1 + placements.Length * Words + 1;
        if (_buffer.Length < words) _buffer = new double[Math.Max(words, _buffer.Length * 2)];
        var buffer = _buffer;
        buffer[0] = placements.Length;
        for (var i = 0; i < placements.Length; i++)
        {
            var (p, at) = (placements[i], 1 + i * Words);
            (buffer[at], buffer[at + 1], buffer[at + 2], buffer[at + 3]) = (p.X, p.Y, p.Depth, (int)p.Visibility);
        }
        buffer[words - 1] = version;
        return new ArraySegment<double>(buffer, 0, words);
    }

    /// <summary>
    /// Identity of the annotation list as a host that builds its own labels needs it: the annotations (by reference) and
    /// their names, in order. 0 for no annotations, never 0 otherwise; computed without allocating, exact as a double.
    /// </summary>
    internal static int Version(Scene? scene)
    {
        if (scene is not { Annotations.Count: > 0 } annotated) return 0;
        var hash = (uint)annotated.Annotations.Count * 2654435761u;
        foreach (var annotation in annotated.Annotations)
            hash = (hash ^ (uint)RuntimeHelpers.GetHashCode(annotation) ^ (uint)(annotation.Name?.GetHashCode() ?? 0) * 31) * 16777619u;
        return (int)(hash | 1);
    }

    /// <summary>The names of the scene's annotations in order, as a JSON array of strings (a null name as an empty string).</summary>
    internal static string Names(Scene? scene)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartArray();
            if (scene is not null) foreach (var annotation in scene.Annotations) json.WriteStringValue(annotation.Name ?? "");
            json.WriteEndArray();
        }
        return System.Text.Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
    }
}

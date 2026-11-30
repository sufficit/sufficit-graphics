using System.Globalization;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Debug labels of GPU objects, decided in C# and sent with each create call when <see cref="WebGpuViewOptions.Labels"/>
/// (or the native option) is on: validation messages then name the object, and RenderDoc, PIX, Xcode and WebGPU Inspector
/// captures show them. Passes are labelled by kind (<see cref="PassTiming.Label"/>) and grouped in debug groups.
/// </summary>
internal static class GpuLabels
{
    internal static string Texture(int id, GpuResources resources)
    {
        var texture = resources.Textures[id].Texture;
        return Named("texture", id, texture.Name ?? texture.Image.Name ?? texture.Image.Uri);
    }

    internal static string Material(int id, GpuResources resources) => Named("material", id, resources.MaterialName(id));

    internal static string Mesh(int id, GpuResources resources)
    {
        var primitive = resources.Meshes[id];
        return string.Create(CultureInfo.InvariantCulture, $"mesh {id} ({primitive.VertexCount} vertices)");
    }

    internal static string Pipeline(int id, GpuResources resources)
    {
        var key = resources.Pipelines[id];
        return string.Create(CultureInfo.InvariantCulture,
            $"pipeline {id} ({(key.Blend ? "blend" : "opaque")}, {key.Topology}{(key.Cull ? "" : ", double-sided")}{(key.Mask ? ", mask" : "")})");
    }

    private static string Named(string kind, int id, string? name) =>
        string.IsNullOrEmpty(name) ? string.Create(CultureInfo.InvariantCulture, $"{kind} {id}") : string.Create(CultureInfo.InvariantCulture, $"{kind} {id} {name}");
}

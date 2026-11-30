using System.Text.Json.Serialization;

namespace Sufficit.Graphics.WebGpu;

/// <summary>Source-generated JSON for the worker host (no reflection in a trimmed WebAssembly build).</summary>
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(WebGpuStats))]
[JsonSerializable(typeof(double[]))]
internal sealed partial class WebGpuJsonContext : JsonSerializerContext;

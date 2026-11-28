using Sufficit.Graphics.Assets;
using System.Globalization;
using System.Numerics;

namespace Sufficit.Graphics.Formats.Obj;

public sealed partial class ObjReader
{
    private sealed class Builder
    {
        public string? Name { get; set; }
        public Dictionary<string, PrimitiveBuilder> Primitives { get; } = new(StringComparer.Ordinal);
    }
}

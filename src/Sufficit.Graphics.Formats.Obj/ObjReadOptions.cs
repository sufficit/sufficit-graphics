namespace Sufficit.Graphics.Formats.Obj;

/// <summary>Options for <see cref="ObjReader"/>.</summary>
public sealed class ObjReadOptions
{
    /// <summary>Resolves <c>mtllib</c> and texture paths. Defaults to files next to the OBJ.</summary>
    public Func<string, byte[]?>? ResolveFile { get; set; }
    /// <summary>Flip V (OBJ uses bottom-left origin; glTF uses top-left). Default true.</summary>
    public bool FlipV { get; set; } = true;
    /// <summary>Compute smooth normals when the file has none.</summary>
    public bool GenerateMissingNormals { get; set; } = true;
}


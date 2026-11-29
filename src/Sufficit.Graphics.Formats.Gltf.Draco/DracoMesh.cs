// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Decoded geometry: faces as point indices and the attributes in their declaration order.</summary>
internal sealed class DracoMesh
{
    public int[] Faces { get; set; } = [];
    public int PointCount { get; set; }
    public List<PointAttribute> Attributes { get; } = [];

    public int FaceCount => Faces.Length / 3;

    /// <summary>First attribute of a type, or -1 (Draco <c>GetNamedAttributeId</c>).</summary>
    public int NamedAttribute(int type) => Attributes.FindIndex(a => a.Type == type);
}

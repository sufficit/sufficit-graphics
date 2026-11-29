// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Seams and traversal order of one attribute with its own connectivity (Draco <c>AttributeData</c>).</summary>
internal sealed class EdgebreakerAttributeData
{
    public int DecoderId { get; set; } = -1;
    public bool ConnectivityUsed { get; set; } = true;
    public AttributeCornerTable? Connectivity { get; set; }
    public EncodingData Encoding { get; } = new();
    public List<int> SeamCorners { get; } = [];
}

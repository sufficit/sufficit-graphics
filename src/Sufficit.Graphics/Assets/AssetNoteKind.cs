namespace Sufficit.Graphics.Assets;

/// <summary>What an <see cref="AssetNote"/> reports about a loaded asset. Values are stable; new kinds are only appended.</summary>
public enum AssetNoteKind
{
    /// <summary>An extension in <c>extensionsUsed</c> that the reader does not implement: its data is ignored and the asset may look different.</summary>
    IgnoredExtension = 0,
    /// <summary>An extension in <c>extensionsRequired</c> that the reader implements (the asset cannot be read without it).</summary>
    RequiredExtension = 1,
    /// <summary>Primitives without normals got smooth normals computed on load.</summary>
    DerivedNormals = 2,
    /// <summary>Primitives with a normal map but no tangents: tangents were computed on load, or (when that is off or impossible) the shader derives a tangent frame from screen derivatives.</summary>
    DerivedTangents = 3,
    /// <summary>KTX2 (Basis Universal) textures: they need a transcoder (the browser loads one on demand; natively <c>UseKtx2()</c>).</summary>
    Ktx2Textures = 4,
    /// <summary>Compressed geometry decoded on load (Draco primitives or meshopt buffer views).</summary>
    CompressedGeometry = 5,
}

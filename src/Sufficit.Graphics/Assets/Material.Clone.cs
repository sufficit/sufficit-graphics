namespace Sufficit.Graphics.Assets;

public sealed partial class Material
{
    /// <summary>
    /// A copy that can be edited without touching this material: every factor, flag and texture slot is copied, and
    /// <see cref="Extras"/> gets its own dictionary. Textures and their transforms are shared, not duplicated, so the copy
    /// costs no extra image memory. Typical use: highlight one node whose material other nodes also use.
    /// </summary>
    public Material Clone()
    {
        var copy = (Material)MemberwiseClone();
        copy.Extras = new Dictionary<string, string>(Extras, StringComparer.Ordinal);
        return copy;
    }
}

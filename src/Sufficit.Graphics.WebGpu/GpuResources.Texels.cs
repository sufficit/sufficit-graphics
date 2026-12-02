using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class GpuResources
{
    // Raw images (Image.FromPixels) with the version each texture id was last sent at.
    private readonly List<(int Id, Image Image, int Version)> _rawTextures = [];

    /// <summary>Ids of uploaded textures whose raw texels changed (<see cref="Image.SetPixels"/>): written again in place.</summary>
    internal List<int> PendingTextureUpdates { get; } = [];

    private void TrackRaw(int id, Texture texture)
    {
        if (texture.Image.IsRaw) _rawTextures.Add((id, texture.Image, texture.Image.Version));
    }

    /// <summary>
    /// Records the raw textures whose <see cref="Image.Version"/> moved since the last call. One comparison per raw texture
    /// and no allocation while nothing changes; returns true when any did.
    /// </summary>
    internal bool RefreshTexels()
    {
        var changed = false;
        for (var i = 0; i < _rawTextures.Count; i++)
        {
            var (id, image, version) = _rawTextures[i];
            if (image.Version == version) continue;
            _rawTextures[i] = (id, image, image.Version);
            if (IsTextureReleased(id) || PendingTextureUpdates.Contains(id)) continue;
            PendingTextureUpdates.Add(id);
            changed = true;
        }
        return changed;
    }

    // Released textures stop being watched (and let their images be collected).
    private void ForgetReleasedTexels()
    {
        for (var i = _rawTextures.Count - 1; i >= 0; i--)
            if (_releasedTextures.Contains(_rawTextures[i].Id)) _rawTextures.RemoveAt(i);
        for (var i = PendingTextureUpdates.Count - 1; i >= 0; i--)
            if (_releasedTextures.Contains(PendingTextureUpdates[i])) PendingTextureUpdates.RemoveAt(i);
    }
}

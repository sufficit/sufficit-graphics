using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.Tests;

public class MaterialCloneTests
{
    [Fact]
    public void ACloneCopiesEverythingAndEditsStayLocal()
    {
        var texture = new Texture { Name = "bark", Image = new Image { Name = "bark", Data = new byte[] { 1, 2, 3 } } };
        var original = new Material
        {
            Name = "bark", BaseColorFactor = new(.4f, .3f, .2f, 1), RoughnessFactor = .8f, AlphaMode = AlphaMode.Mask, DoubleSided = true,
            ClearcoatFactor = .5f, BaseColorTexture = new TextureReference { Texture = texture }
        };
        original.Extras["origin"] = "catalog";

        var copy = original.Clone();
        Assert.NotSame(original, copy);
        Assert.Equal(original.BaseColorFactor, copy.BaseColorFactor);
        Assert.Equal((original.RoughnessFactor, original.AlphaMode, original.DoubleSided, original.ClearcoatFactor),
            (copy.RoughnessFactor, copy.AlphaMode, copy.DoubleSided, copy.ClearcoatFactor));
        // Textures are shared: no image is duplicated.
        Assert.Same(texture, copy.BaseColorTexture!.Texture);
        Assert.Equal("catalog", copy.Extras["origin"]);

        copy.EmissiveFactor = new(1, .6f, .1f);
        copy.Extras["origin"] = "highlight";
        Assert.Equal(System.Numerics.Vector3.Zero, original.EmissiveFactor);
        Assert.Equal("catalog", original.Extras["origin"]);
    }
}

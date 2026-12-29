using System.Text;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

/// <summary>How the shader features of a material and of a frame are decided, and their WGSL declarations.</summary>
internal static class ShaderFeatureSet
{
    /// <summary>Bits that belong to the scene (header word 41) rather than to a material (the pipeline key).</summary>
    internal const ShaderFeatures SceneBits = ShaderFeatures.LocalLights | ShaderFeatures.LocalShadows | ShaderFeatures.ShadowTint
        | ShaderFeatures.DebugViews | ShaderFeatures.SunShadows;

    /// <summary>
    /// The features material <paramref name="material"/> needs. A terrain material never
    /// takes <see cref="ShaderFeatures.ExtensionTextures"/>: its splat and normal maps are read behind the terrain bits, so
    /// its pipelines compile no lookup for the extension slots it cannot use (C31), and <paramref name="terrain"/> decides
    /// which of the terrain bits it gets.
    /// </summary>
    internal static ShaderFeatures Of(Material? material, TerrainQuality terrain = TerrainQuality.High)
    {
        if (material is null) return ShaderFeatures.CoreMapSpecialization;
        var features = ShaderFeatures.None;
        if (material.AlphaMode == AlphaMode.Mask) features |= ShaderFeatures.Mask;
        if (material.Terrain is { } layers)
        {
            features |= ShaderFeatures.Terrain;
            if (terrain == TerrainQuality.High && HasNormalMap(layers)) features |= ShaderFeatures.TerrainNormals;
            if (terrain != TerrainQuality.Low) features |= ShaderFeatures.TerrainHeight;
        }
        else
        {
            features |= CoreMaps(material);
            if (HasExtensionTexture(material)) features |= ShaderFeatures.ExtensionTextures;
        }
        if (material.TransmissionFactor != 0) features |= ShaderFeatures.Transmission;
        if (material.DiffuseTransmissionFactor > 0) features |= ShaderFeatures.DiffuseTransmission;
        if (material.ClearcoatFactor != 0) features |= ShaderFeatures.Clearcoat;
        if (material.SheenColorFactor != System.Numerics.Vector3.Zero) features |= ShaderFeatures.Sheen;
        if (material.IridescenceFactor != 0) features |= ShaderFeatures.Iridescence;
        if (material.AnisotropyStrength > 0) features |= ShaderFeatures.Anisotropy;
        return features;
    }

    /// <summary>The features the scene needs this frame: stable facts (visible lights, resident shadow arrays, debug view).</summary>
    internal static ShaderFeatures OfScene(int localLights, bool localShadows, bool shadowTint, bool sunShadows, DebugView view)
    {
        var features = ShaderFeatures.None;
        if (localLights > 0) features |= ShaderFeatures.LocalLights;
        if (localShadows) features |= ShaderFeatures.LocalShadows;
        if (shadowTint) features |= ShaderFeatures.ShadowTint;
        // SunUnshadowed only drops the lookup: with the debug code compiled in, its timing would not compare with None.
        if (sunShadows && view != DebugView.SunUnshadowed) features |= ShaderFeatures.SunShadows;
        if (view is not (DebugView.None or DebugView.SunUnshadowed or DebugView.AmbientUnsampled)) features |= ShaderFeatures.DebugViews;
        return features;
    }

    /// <summary>
    /// Scene features that may turn on without a new load (header word 42), so the executors can compile their pipelines
    /// ahead of time: local lights when the scene has a point or spot light (visible or not), and local shadows when such a
    /// light could get a shadow budget. Debug views and transmissive tint are not anticipated.
    /// </summary>
    internal static ShaderFeatures Likely(List<Node> lights, LocalShadowBudget budget)
    {
        var features = ShaderFeatures.None;
        foreach (var node in lights)
        {
            var kind = node.Light!.Kind;
            if (kind == LightKind.Directional) continue;
            features |= ShaderFeatures.LocalLights;
            if ((kind == LightKind.Spot ? budget.Spots : budget.Points) > 0) return features | ShaderFeatures.LocalShadows;
        }
        return features;
    }

    private static ShaderFeatures CoreMaps(Material material)
    {
        var features = ShaderFeatures.CoreMapSpecialization;
        if (MaterialBlock.Has(material.BaseColorTexture) != 0) features |= ShaderFeatures.BaseColorMap;
        if (MaterialBlock.Has(material.MetallicRoughnessTexture) != 0) features |= ShaderFeatures.MetallicRoughnessMap;
        if (MaterialBlock.Has(material.NormalTexture) != 0) features |= ShaderFeatures.NormalMap;
        if (MaterialBlock.Has(material.OcclusionTexture) != 0) features |= ShaderFeatures.OcclusionMap;
        if (MaterialBlock.Has(material.EmissiveTexture) != 0) features |= ShaderFeatures.EmissiveMap;
        return features;
    }

    private static bool HasNormalMap(TerrainLayers terrain)
    {
        var count = Math.Min(terrain.Layers.Count, TerrainLayers.MaxLayers);
        for (var layer = 0; layer < count; layer++)
            if (terrain.Layers[layer].Normal is { } reference && !reference.Texture.Image.Data.IsEmpty) return true;
        return false;
    }

    private static bool HasExtensionTexture(Material material)
    {
        for (var slot = MaterialBlock.CoreSlots; slot < MaterialBlock.SlotCount; slot++)
            if (MaterialBlock.Slot(material, slot) is { } reference && !reference.Texture.Image.Data.IsEmpty) return true;
        return false;
    }

    /// <summary>WGSL: the override, one constant per bit (<c>F_MASK</c>, ...) and <c>feature(bit)</c>.</summary>
    internal static string Wgsl => field ??= Declarations();

    private static string Declarations()
    {
        var text = new StringBuilder();
        text.Append("""
            // Compile-time specialisation (ShaderFeatures in C#): the executor sets the bits of the pipeline's material and of
            // the scene, and the compiler removes the code behind a clear bit. The default keeps everything.
            override features: u32 = 0xFFFFFFFFu;
            fn feature(bit: u32) -> bool { return (features & bit) != 0u; }

            """);
        foreach (var value in Enum.GetValues<ShaderFeatures>())
        {
            if (value is ShaderFeatures.None or ShaderFeatures.All) continue;
            text.Append("const F_").Append(Constant(value.ToString())).Append(" = ").Append((uint)value).Append("u;\n");
        }
        return text.ToString();
    }

    // PascalCase to UPPER_SNAKE: LocalLights -> LOCAL_LIGHTS.
    private static string Constant(string name)
    {
        var text = new StringBuilder();
        for (var i = 0; i < name.Length; i++)
        {
            if (i > 0 && char.IsUpper(name[i])) text.Append('_');
            text.Append(char.ToUpperInvariant(name[i]));
        }
        return text.ToString();
    }
}

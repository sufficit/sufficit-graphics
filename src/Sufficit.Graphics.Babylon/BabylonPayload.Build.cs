using System.Numerics;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.Babylon;

internal static partial class BabylonPayload
{
    internal static Payload Build(Scene scene, List<Node> nodes, Dictionary<Node, int> ids)
    {
        var images = new List<Image>();
        var imageIds = new Dictionary<Image, int>(ReferenceEqualityComparer.Instance);
        var materials = new List<Material>();
        var materialIds = new Dictionary<Material, int>(ReferenceEqualityComparer.Instance);
        var skins = new List<Skin>();
        var skinIds = new Dictionary<Skin, int>(ReferenceEqualityComparer.Instance);
        var cameras = new List<Camera>();
        var lights = new List<Light>();

        int Id<T>(List<T> list, Dictionary<T, int> map, T item) where T : class
        {
            if (map.TryGetValue(item, out var id)) return id;
            map[item] = list.Count;
            list.Add(item);
            return list.Count - 1;
        }

        TextureData? Tex(TextureReference? reference)
        {
            if (reference is null || reference.Texture.Image.Data.IsEmpty) return null;
            var t = reference.Transform;
            return new TextureData(Id(images, imageIds, reference.Texture.Image), reference.TexCoord, reference.Scale,
                t is { } x ? [x.Offset.X, x.Offset.Y, x.Rotation, x.Scale.X, x.Scale.Y] : null,
                (int)reference.Texture.Sampler.WrapS, (int)reference.Texture.Sampler.WrapT, (int)reference.Texture.Sampler.MagFilter);
        }

        var nodeData = nodes.Select(n => new NodeData(n.Name, n.Parent is null ? -1 : ids[n.Parent],
            [n.Translation.X, n.Translation.Y, n.Translation.Z], [n.Rotation.X, n.Rotation.Y, n.Rotation.Z, n.Rotation.W],
            [n.Scale.X, n.Scale.Y, n.Scale.Z], n.Visible,
            n.Camera is { } c ? AddTo(cameras, c) : -1, n.Light is { } l ? AddTo(lights, l) : -1)).ToArray();

        var primitives = new List<PrimitiveData>();
        foreach (var node in nodes)
        {
            if (node.Mesh is not { } mesh) continue;
            var skin = node.Skin is { } s ? Id(skins, skinIds, s) : -1;
            foreach (var p in mesh.Primitives)
            {
                if (p.Positions.Length == 0) continue;
                var material = p.Material is { } m ? Id(materials, materialIds, m) : -1;
                // Babylon draws strips and fans through fill modes; expanding keeps one code path for triangles.
                var expand = p.Topology is PrimitiveTopology.TriangleStrip or PrimitiveTopology.TriangleFan;
                var indices = expand ? p.GetTriangleIndices() : p.Indices;
                var topology = expand ? PrimitiveTopology.Triangles : p.Topology;
                primitives.Add(new PrimitiveData(ids[node], material, (int)topology, skin, Bytes(p.Positions),
                    p.Normals is null ? null : Bytes(p.Normals), p.Tangents is null ? null : Bytes(p.Tangents),
                    p.TexCoords.Count > 0 ? Bytes(p.TexCoords[0]) : null, p.TexCoords.Count > 1 ? Bytes(p.TexCoords[1]) : null,
                    p.Colors is null ? null : Bytes(p.Colors),
                    p.Joints is null ? null : Bytes(p.Joints.Select(j => new Vector4(j.J0, j.J1, j.J2, j.J3)).ToArray()),
                    p.Weights is null ? null : Bytes(p.Weights), indices is null ? null : Bytes(indices), mesh.Name ?? node.Name));
            }
        }

        var materialData = materials.Select(m => new MaterialData(m.Name,
            [m.BaseColorFactor.X, m.BaseColorFactor.Y, m.BaseColorFactor.Z, m.BaseColorFactor.W], m.MetallicFactor, m.RoughnessFactor,
            [m.EmissiveFactor.X, m.EmissiveFactor.Y, m.EmissiveFactor.Z], m.EmissiveStrength, (int)m.AlphaMode, m.AlphaCutoff,
            m.DoubleSided, m.Unlit, Tex(m.BaseColorTexture), Tex(m.MetallicRoughnessTexture), Tex(m.NormalTexture),
            Tex(m.OcclusionTexture), Tex(m.EmissiveTexture))).ToArray();

        var skinData = skins.Select(skin =>
        {
            var root = SkeletonRoot(skin);
            var meshParent = root?.Parent;
            var matrices = Enumerable.Range(0, skin.Joints.Count).Select(skin.InverseBind).ToArray();
            return new SkinData(skin.Name, skin.Joints.Select(j => ids[j]).ToArray(), root is null ? -1 : ids[root],
                meshParent is null ? -1 : ids[meshParent], Bytes(matrices));
        }).ToArray();

        return new Payload(nodeData,
            images.Select(i => new ImageData(i.MimeType, i.Data.ToArray(), i.Name)).ToArray(),
            materialData, [.. primitives], skinData,
            cameras.Select(c => new CameraData((int)c.Projection, c.YFov, c.ZNear, c.ZFar ?? 0, c.XMag, c.YMag)).ToArray(),
            lights.Select(l => new LightData((int)l.Kind, [l.Color.X, l.Color.Y, l.Color.Z], l.Intensity, l.Range ?? 0, l.InnerConeAngle, l.OuterConeAngle)).ToArray());

        static int AddTo<T>(List<T> list, T item) { list.Add(item); return list.Count - 1; }
    }
}

using System.Numerics;
using System.Text.Json;
using Sufficit.Graphics.Animation;

namespace Sufficit.Graphics.Formats.Gltf;

public sealed partial class GltfReader
{
    private Mesh ReadMesh(JsonElement element)
    {
        var mesh = new Mesh { Name = Name(element), MorphWeights = Floats(element, "weights", []) };
        string[]? targetNames = null;
        if (element.TryGetProperty("extras", out var extras) && extras.ValueKind == JsonValueKind.Object &&
            extras.TryGetProperty("targetNames", out var names) && names.ValueKind == JsonValueKind.Array)
            targetNames = names.EnumerateArray().Select(n => n.GetString() ?? string.Empty).ToArray();

        foreach (var item in Required(element, "primitives").EnumerateArray())
        {
            var attributes = Required(item, "attributes");
            if (Extension(item, GltfExtensions.DracoMeshCompression) is { } draco) DecodeDraco(item, attributes, draco);
            else ClearDecoded();
            if (!attributes.TryGetProperty("POSITION", out var position)) continue;
            var primitive = new MeshPrimitive
            {
                Topology = (PrimitiveTopology)Int(item, "mode", (int)PrimitiveTopology.Triangles),
                Positions = ReadVector3(position.GetInt32())
            };
            if (Index(attributes, "NORMAL") is { } normal) primitive.Normals = ReadVector3(normal);
            if (Index(attributes, "TANGENT") is { } tangent) primitive.Tangents = ReadVector4(tangent);
            for (var set = 0; Index(attributes, $"TEXCOORD_{set}") is { } uv; set++) primitive.TexCoords.Add(ReadVector2(uv));
            if (Index(attributes, "COLOR_0") is { } color) primitive.Colors = ReadVector4(color);
            if (Index(attributes, "JOINTS_0") is { } joints)
            {
                var data = ReadAccessor(joints, out var c);
                Expect(joints, c, 4);
                primitive.Joints = new JointIndices[data.Length / 4];
                for (var i = 0; i < primitive.Joints.Length; i++)
                    primitive.Joints[i] = new JointIndices((ushort)data[4 * i], (ushort)data[4 * i + 1], (ushort)data[4 * i + 2], (ushort)data[4 * i + 3]);
            }
            if (Index(attributes, "WEIGHTS_0") is { } weights) primitive.Weights = ReadVector4(weights);
            primitive.Indices = Index(item, "indices") is { } indices ? ReadIndices(indices) : _dracoIndices;
            if (Index(item, "material") is { } material)
            {
                if (material < 0 || material >= _materials.Length) throw new GltfException($"Reference materials[{material}] does not exist.");
                primitive.Material = _materials[material];
            }
            ReadVariantMappings(item, primitive);
            if (item.TryGetProperty("targets", out var targets))
            {
                var t = 0;
                foreach (var target in targets.EnumerateArray())
                {
                    primitive.Targets.Add(new MorphTarget
                    {
                        Name = targetNames is not null && t < targetNames.Length ? targetNames[t] : null,
                        Positions = Index(target, "POSITION") is { } p ? ReadVector3(p) : null,
                        Normals = Index(target, "NORMAL") is { } n ? ReadVector3(n) : null,
                        Tangents = Index(target, "TANGENT") is { } tg ? ReadVector3(tg) : null
                    });
                    t++;
                }
            }
            Validate(primitive);
            if (primitive.Normals is null && _options.GenerateMissingNormals &&
                primitive.Topology is PrimitiveTopology.Triangles or PrimitiveTopology.TriangleStrip or PrimitiveTopology.TriangleFan)
            {
                primitive.ComputeNormals();
                _derivedNormals++;
            }
            // The specification asks for MikkTSpace tangents when a normal-mapped primitive has none; a frame from screen
            // derivatives differs per pixel and cost DamagedHelmet 1.9 dB against the Cycles reference.
            if (primitive.Tangents is null && _options.GenerateMissingTangents && primitive.Material?.NormalTexture is { } normalMap &&
                primitive.Topology is PrimitiveTopology.Triangles or PrimitiveTopology.TriangleStrip or PrimitiveTopology.TriangleFan &&
                primitive.ComputeTangents(normalMap.TexCoord))
                _derivedTangents++;
            mesh.Primitives.Add(primitive);
        }
        ClearDecoded();
        return mesh;
    }

    private static void Validate(MeshPrimitive primitive)
    {
        var count = primitive.VertexCount;
        void Check(int? length, string name)
        {
            if (length is { } l && l != count) throw new GltfException($"Attribute {name} has {l} elements; POSITION has {count}.");
        }
        Check(primitive.Normals?.Length, "NORMAL");
        Check(primitive.Tangents?.Length, "TANGENT");
        Check(primitive.Colors?.Length, "COLOR_0");
        Check(primitive.Joints?.Length, "JOINTS_0");
        Check(primitive.Weights?.Length, "WEIGHTS_0");
        foreach (var uv in primitive.TexCoords) Check(uv.Length, "TEXCOORD_n");
        if (primitive.Indices is { } indices)
            foreach (var i in indices)
                if (i >= count) throw new GltfException($"Index {i} exceeds the vertex count {count}.");
    }

    private static Camera ReadCamera(JsonElement element)
    {
        var camera = new Camera { Name = Name(element) };
        if (element.TryGetProperty("perspective", out var perspective))
        {
            camera.Projection = CameraProjection.Perspective;
            camera.YFov = Float(perspective, "yfov", .8f);
            camera.AspectRatio = perspective.TryGetProperty("aspectRatio", out var a) ? a.GetSingle() : null;
            camera.ZNear = Float(perspective, "znear", .01f);
            camera.ZFar = perspective.TryGetProperty("zfar", out var f) ? f.GetSingle() : null;
        }
        else if (element.TryGetProperty("orthographic", out var orthographic))
        {
            camera.Projection = CameraProjection.Orthographic;
            camera.XMag = Float(orthographic, "xmag", 1);
            camera.YMag = Float(orthographic, "ymag", 1);
            camera.ZNear = Float(orthographic, "znear", .01f);
            camera.ZFar = Float(orthographic, "zfar", 1000);
        }
        return camera;
    }

    private static Light ReadLight(JsonElement element)
    {
        var color = Floats(element, "color", [1, 1, 1]);
        var light = new Light
        {
            Name = Name(element),
            Kind = (element.TryGetProperty("type", out var t) ? t.GetString() : null) switch
            {
                "point" => LightKind.Point,
                "spot" => LightKind.Spot,
                _ => LightKind.Directional
            },
            Color = new Vector3(color[0], color[1], color[2]),
            Intensity = Float(element, "intensity", 1),
            Range = element.TryGetProperty("range", out var r) ? r.GetSingle() : null
        };
        if (element.TryGetProperty("spot", out var spot))
        {
            light.InnerConeAngle = Float(spot, "innerConeAngle", 0);
            light.OuterConeAngle = Float(spot, "outerConeAngle", MathF.PI / 4);
        }
        return light;
    }

    private void ReadNode(JsonElement element, Node node)
    {
        node.Name = Name(element);
        if (element.TryGetProperty("matrix", out _))
        {
            var m = Floats(element, "matrix", []);
            if (m.Length != 16) throw new GltfException("Node matrix must have 16 elements.");
            var matrix = ToMatrix(m);
            if (Matrix4x4.Decompose(matrix, out var scale, out var rotation, out var translation))
                (node.Scale, node.Rotation, node.Translation) = (scale, Quaternion.Normalize(rotation), translation);
            else node.Translation = matrix.Translation;
        }
        else
        {
            var t = Floats(element, "translation", [0, 0, 0]);
            var r = Floats(element, "rotation", [0, 0, 0, 1]);
            var s = Floats(element, "scale", [1, 1, 1]);
            node.Translation = new Vector3(t[0], t[1], t[2]);
            node.Rotation = Quaternion.Normalize(new Quaternion(r[0], r[1], r[2], r[3]));
            node.Scale = new Vector3(s[0], s[1], s[2]);
        }
        if (Index(element, "mesh") is { } mesh) node.Mesh = mesh >= 0 && mesh < _meshes.Length ? _meshes[mesh] : throw new GltfException($"Reference meshes[{mesh}] does not exist.");
        if (Index(element, "skin") is { } skin) node.Skin = skin >= 0 && skin < _skins.Length ? _skins[skin] : throw new GltfException($"Reference skins[{skin}] does not exist.");
        if (Index(element, "camera") is { } camera) node.Camera = camera >= 0 && camera < _cameras.Length ? _cameras[camera] : throw new GltfException($"Reference cameras[{camera}] does not exist.");
        if (Extension(element, GltfExtensions.LightsPunctual) is { } light && Index(light, "light") is { } l)
            node.Light = l >= 0 && l < _lights.Length ? _lights[l] : throw new GltfException($"Reference lights[{l}] does not exist.");
        if (element.TryGetProperty("weights", out _)) node.MorphWeights = Floats(element, "weights", []);
        if (Extension(element, GltfExtensions.MeshGpuInstancing) is { } instancing) node.Instances = ReadInstances(instancing);
        if (element.TryGetProperty("children", out var children))
            foreach (var child in children.EnumerateArray())
            {
                var c = NodeAt(child.GetInt32());
                if (c.Parent is not null) throw new GltfException($"Node {child.GetInt32()} has more than one parent.");
                node.AddChild(c);
            }
        if (element.TryGetProperty("extras", out var extras) && extras.ValueKind == JsonValueKind.Object)
            foreach (var property in extras.EnumerateObject())
                node.Extras[property.Name] = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString()! : property.Value.GetRawText();
    }

    private void ReadSkin(JsonElement element, Skin skin)
    {
        skin.Name = Name(element);
        foreach (var joint in Required(element, "joints").EnumerateArray()) skin.Joints.Add(NodeAt(joint.GetInt32()));
        if (Index(element, "inverseBindMatrices") is { } matrices) skin.InverseBindMatrices = ReadMatrices(matrices);
        if (Index(element, "skeleton") is { } skeleton) skin.Skeleton = NodeAt(skeleton);
    }

    private AnimationClip ReadAnimation(JsonElement element)
    {
        var clip = new AnimationClip { Name = Name(element) };
        var samplers = Required(element, "samplers");
        var cache = new Dictionary<int, AnimationSampler>();
        foreach (var channel in Required(element, "channels").EnumerateArray())
        {
            var target = Required(channel, "target");
            if (Index(target, "node") is not { } nodeIndex) continue; // KHR_animation_pointer targets are not modelled yet.
            var path = Required(target, "path").GetString() switch
            {
                "translation" => AnimationPath.Translation,
                "rotation" => AnimationPath.Rotation,
                "scale" => AnimationPath.Scale,
                "weights" => AnimationPath.Weights,
                var other => throw new GltfException($"Unknown animation path '{other}'.")
            };
            var samplerIndex = Required(channel, "sampler").GetInt32();
            if (!cache.TryGetValue(samplerIndex, out var sampler))
            {
                var definition = samplers[samplerIndex];
                var interpolation = (definition.TryGetProperty("interpolation", out var i) ? i.GetString() : null) switch
                {
                    "STEP" => Interpolation.Step,
                    "CUBICSPLINE" => Interpolation.CubicSpline,
                    _ => Interpolation.Linear
                };
                var times = ReadAccessor(Required(definition, "input").GetInt32(), out _);
                var values = ReadAccessor(Required(definition, "output").GetInt32(), out var components);
                sampler = new AnimationSampler { Times = times, Values = values, Components = components, Interpolation = interpolation };
                cache[samplerIndex] = sampler;
            }
            if (path == AnimationPath.Weights)
            {
                // Output holds one weight per target per key (three groups per key for cubic splines).
                var keys = Math.Max(1, sampler.Times.Length) * (sampler.Interpolation == Interpolation.CubicSpline ? 3 : 1);
                sampler = new AnimationSampler { Times = sampler.Times, Values = sampler.Values, Components = sampler.Values.Length / keys, Interpolation = sampler.Interpolation };
            }
            clip.Channels.Add(new AnimationChannel { Target = NodeAt(nodeIndex), Path = path, Sampler = sampler });
        }
        return clip;
    }
}

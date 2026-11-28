using System.Globalization;
using System.Numerics;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.Formats.Obj;

/// <summary>Reads Wavefront OBJ (+MTL) into a <see cref="Scene"/>. Each object/group becomes a node; each material a primitive.</summary>
public sealed partial class ObjReader
{
    private readonly ObjReadOptions _options;
    private readonly List<Vector3> _positions = [];
    private readonly List<Vector3> _colors = [];
    private readonly List<Vector2> _uvs = [];
    private readonly List<Vector3> _normals = [];
    private readonly Dictionary<string, Material> _materials = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Texture> _textures = new(StringComparer.Ordinal);
    private readonly Scene _scene = new();
    private Builder? _current;
    private readonly List<Builder> _groups = [];
    private string _material = string.Empty;
    private bool _hasColors;

    private ObjReader(ObjReadOptions options) => _options = options;

    /// <summary>Loads an OBJ file.</summary>
    public static Scene Load(string path, ObjReadOptions? options = null)
    {
        options ??= new ObjReadOptions();
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        options.ResolveFile ??= file =>
        {
            var full = Path.GetFullPath(Path.Combine(directory, file.Replace('\\', Path.DirectorySeparatorChar)));
            return File.Exists(full) ? File.ReadAllBytes(full) : null;
        };
        using var reader = new StreamReader(path);
        var scene = Read(reader, options);
        scene.Name ??= Path.GetFileNameWithoutExtension(path);
        return scene;
    }

    /// <summary>Reads OBJ text.</summary>
    public static Scene Read(TextReader text, ObjReadOptions? options = null) => new ObjReader(options ?? new ObjReadOptions()).Parse(text);

    private Scene Parse(TextReader text)
    {
        var lineNumber = 0;
        foreach (var raw in Lines(text))
        {
            lineNumber++;
            var line = StripComment(raw);
            if (line.Length == 0) continue;
            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            try
            {
                switch (parts[0])
                {
                    case "v":
                        _positions.Add(new Vector3(F(parts[1]), F(parts[2]), F(parts[3])));
                        if (parts.Length >= 7) { _hasColors = true; _colors.Add(new Vector3(F(parts[4]), F(parts[5]), F(parts[6]))); }
                        else _colors.Add(Vector3.One);
                        break;
                    case "vt":
                        var v = parts.Length > 2 ? F(parts[2]) : 0;
                        _uvs.Add(new Vector2(F(parts[1]), _options.FlipV ? 1 - v : v));
                        break;
                    case "vn":
                        _normals.Add(new Vector3(F(parts[1]), F(parts[2]), F(parts[3])));
                        break;
                    case "f":
                        Face(parts);
                        break;
                    case "o":
                    case "g":
                        StartGroup(parts.Length > 1 ? string.Join(' ', parts.Skip(1)) : null);
                        break;
                    case "usemtl":
                        _material = parts.Length > 1 ? string.Join(' ', parts.Skip(1)) : string.Empty;
                        break;
                    case "mtllib":
                        foreach (var file in MtlFiles(line)) LoadMtl(file);
                        break;
                }
            }
            catch (Exception e) when (e is FormatException or IndexOutOfRangeException or ArgumentOutOfRangeException)
            {
                throw new FormatException($"OBJ line {lineNumber}: '{raw.Trim()}' is invalid.", e);
            }
        }

        foreach (var group in _groups.Where(g => g.Primitives.Count > 0))
        {
            var mesh = new Mesh { Name = group.Name };
            foreach (var (materialName, builder) in group.Primitives)
            {
                var primitive = builder.Build(_hasColors);
                if (_materials.TryGetValue(materialName, out var material)) primitive.Material = material;
                if (primitive.Normals is null && _options.GenerateMissingNormals) primitive.ComputeNormals();
                mesh.Primitives.Add(primitive);
            }
            _scene.Meshes.Add(mesh);
            _scene.Nodes.Add(new Node(group.Name) { Mesh = mesh });
        }
        _scene.Materials.AddRange(_materials.Values);
        _scene.Textures.AddRange(_textures.Values);
        _scene.Images.AddRange(_textures.Values.Select(t => t.Image));
        return _scene;
    }

    private static IEnumerable<string> Lines(TextReader text)
    {
        string? line, pending = null;
        while ((line = text.ReadLine()) is not null)
        {
            // Backslash continues a statement on the next line.
            if (line.EndsWith('\\')) { pending += line[..^1] + " "; continue; }
            yield return pending + line;
            pending = null;
        }
        if (pending is not null) yield return pending;
    }

    private static string StripComment(string line)
    {
        var hash = line.IndexOf('#');
        return (hash >= 0 ? line[..hash] : line).Trim();
    }

    private static IEnumerable<string> MtlFiles(string line)
    {
        // File names may contain spaces; try the whole remainder first.
        var rest = line[6..].Trim();
        return rest.EndsWith(".mtl", StringComparison.OrdinalIgnoreCase) && rest.Count(c => c == '.') == 1 ? [rest] : rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    private static float F(string value) => float.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);

    private void StartGroup(string? name)
    {
        if (_current is not null && _current.Primitives.Count == 0) { _current.Name = name ?? _current.Name; return; }
        _current = new Builder { Name = name };
        _groups.Add(_current);
    }

    private void Face(string[] parts)
    {
        if (_current is null) StartGroup(null);
        var group = _current!;
        if (!group.Primitives.TryGetValue(_material, out var builder)) group.Primitives[_material] = builder = new PrimitiveBuilder();
        var corners = new int[parts.Length - 1];
        for (var i = 1; i < parts.Length; i++)
        {
            var tokens = parts[i].Split('/');
            var p = Resolve(tokens[0], _positions.Count);
            var t = tokens.Length > 1 && tokens[1].Length > 0 ? Resolve(tokens[1], _uvs.Count) : -1;
            var n = tokens.Length > 2 && tokens[2].Length > 0 ? Resolve(tokens[2], _normals.Count) : -1;
            corners[i - 1] = builder.Vertex(p, t, n, this);
        }
        for (var i = 1; i + 1 < corners.Length; i++) builder.Triangle(corners[0], corners[i], corners[i + 1]);
    }

    private static int Resolve(string token, int count)
    {
        var index = int.Parse(token, CultureInfo.InvariantCulture);
        var resolved = index < 0 ? count + index : index - 1;
        if (resolved < 0 || resolved >= count) throw new ArgumentOutOfRangeException(nameof(token), $"Index {index} is out of range.");
        return resolved;
    }

    private void LoadMtl(string file)
    {
        var data = _options.ResolveFile?.Invoke(file);
        if (data is null) return;
        Material? material = null;
        using var reader = new StreamReader(new MemoryStream(data));
        foreach (var raw in Lines(reader))
        {
            var line = StripComment(raw);
            if (line.Length == 0) continue;
            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var key = parts[0].ToLowerInvariant();
            if (key == "newmtl")
            {
                var name = string.Join(' ', parts.Skip(1));
                material = new Material { Name = name, MetallicFactor = 0, RoughnessFactor = 1 };
                _materials[name] = material;
                continue;
            }
            if (material is null || parts.Length < 2) continue;
            switch (key)
            {
                case "kd":
                    var a = material.BaseColorFactor.W;
                    material.BaseColorFactor = new Vector4(F(parts[1]), F(parts[2]), F(parts[3]), a);
                    break;
                case "ke":
                    material.EmissiveFactor = new Vector3(F(parts[1]), F(parts[2]), F(parts[3]));
                    break;
                case "d":
                    SetAlpha(material, F(parts[1]));
                    break;
                case "tr":
                    SetAlpha(material, 1 - F(parts[1]));
                    break;
                case "ns":
                    // Blinn-Phong exponent to perceptual roughness (common approximation).
                    material.RoughnessFactor = Math.Clamp(MathF.Sqrt(2f / (F(parts[1]) + 2)), 0, 1);
                    break;
                case "pr":
                    material.RoughnessFactor = Math.Clamp(F(parts[1]), 0, 1);
                    break;
                case "pm":
                    material.MetallicFactor = Math.Clamp(F(parts[1]), 0, 1);
                    break;
                case "illum" when parts[1] == "0":
                    material.Unlit = true;
                    break;
                case "map_kd":
                    material.BaseColorTexture = Map(parts);
                    break;
                case "map_ke":
                    material.EmissiveTexture = Map(parts);
                    if (material.EmissiveFactor == Vector3.Zero) material.EmissiveFactor = Vector3.One;
                    break;
                case "map_bump" or "bump" or "norm":
                    material.NormalTexture = Map(parts);
                    break;
                case "map_d":
                    if (material.AlphaMode == AlphaMode.Opaque) material.AlphaMode = AlphaMode.Mask;
                    break;
            }
        }
    }

    private static void SetAlpha(Material material, float alpha)
    {
        var c = material.BaseColorFactor;
        material.BaseColorFactor = new Vector4(c.X, c.Y, c.Z, alpha);
        if (alpha < 1) material.AlphaMode = AlphaMode.Blend;
    }

    private TextureReference? Map(string[] parts)
    {
        // Options such as "-bm 1.0" or "-s 1 1 1" precede the file name.
        var scale = 1f;
        var i = 1;
        while (i < parts.Length - 1 && parts[i].StartsWith('-'))
        {
            var option = parts[i++];
            var arguments = option switch { "-s" or "-o" or "-t" => 3, "-bm" or "-mm" => option == "-mm" ? 2 : 1, "-blendu" or "-blendv" or "-clamp" or "-cc" or "-imfchan" or "-texres" or "-boost" => 1, _ => 0 };
            if (option == "-bm" && i < parts.Length) scale = F(parts[i]);
            i += arguments;
        }
        if (i >= parts.Length) return null;
        var file = string.Join(' ', parts.Skip(i));
        if (!_textures.TryGetValue(file, out var texture))
        {
            var data = _options.ResolveFile?.Invoke(file);
            if (data is null) return null;
            texture = new Texture
            {
                Name = Path.GetFileNameWithoutExtension(file),
                Image = new Image { Name = Path.GetFileNameWithoutExtension(file), Uri = file, Data = data, MimeType = Image.DetectMimeType(data, file) }
            };
            _textures[file] = texture;
        }
        return new TextureReference { Texture = texture, Scale = scale };
    }

}

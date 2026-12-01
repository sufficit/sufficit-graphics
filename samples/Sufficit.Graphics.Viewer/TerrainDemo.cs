using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.Viewer;

/// <summary>
/// Layered terrain (C30): a hilly 2 x 2 chunk heightfield, each chunk with its own 32 x 32 splat map and one
/// <see cref="TerrainLayers"/> material sharing four layer textures (sand, grass, rock and dirt, with height blending). With
/// <c>composed</c> the same ground is baked on the CPU into one 512-texel base colour per chunk (what a game did before the
/// terrain material), for cost and memory comparisons.
/// </summary>
public static class TerrainDemo
{
    private const int Chunks = 2, Segments = 64, Splat = 32, Composed = 512;
    private const float ChunkSize = 32, Repeats = 8;

    public static Scene Create(bool composed = false)
    {
        var scene = new Scene { Name = composed ? "terrain-composed" : "terrain" };
        var layers = new[]
        {
            TerrainTextures.Layer("sand", new Vector3(.62f, .52f, .36f), .5f, 1, 3),
            TerrainTextures.Layer("grass", new Vector3(.16f, .34f, .09f), .8f, 2, 4),
            TerrainTextures.Layer("rock", new Vector3(.36f, .35f, .33f), 1.2f, 3, 6),
            TerrainTextures.Layer("dirt", new Vector3(.32f, .22f, .14f), .7f, 4, 5),
        };
        float[] roughness = [.95f, .85f, .7f, .9f];
        for (var cz = 0; cz < Chunks; cz++)
            for (var cx = 0; cx < Chunks; cx++)
            {
                var origin = new Vector2((cx - Chunks / 2f) * ChunkSize, (cz - Chunks / 2f) * ChunkSize);
                var weights = Weights(origin);
                var material = composed ? Bake(weights, layers, $"chunk {cx},{cz}") : Layered(weights, layers, roughness, $"chunk {cx},{cz}");
                var primitive = Heightfield(origin, material);
                scene.Add(new Node($"chunk {cx},{cz}") { Mesh = MeshBuilder.ToMesh($"chunk {cx},{cz}", primitive) });
            }
        return scene;
    }

    /// <summary>Ground height in metres at a world position: rolling hills with a steep ridge.</summary>
    public static float Height(float x, float z) =>
        2.2f * MathF.Sin(x * .11f) * MathF.Cos(z * .09f) + 1.4f * MathF.Sin((x + z) * .23f) + 4 * MathF.Max(0, MathF.Sin(x * .05f - z * .07f) - .4f) * 3;

    private static Vector3 Normal(float x, float z)
    {
        const float e = .25f;
        return Vector3.Normalize(new Vector3(Height(x - e, z) - Height(x + e, z), 2 * e, Height(x, z - e) - Height(x, z + e)));
    }

    // Splat weights per texel: sand low, grass on gentle slopes, rock on steep ones, dirt high up.
    private static Vector4[] Weights(Vector2 origin)
    {
        var weights = new Vector4[Splat * Splat];
        for (var y = 0; y < Splat; y++)
            for (var x = 0; x < Splat; x++)
            {
                var (wx, wz) = (origin.X + (x + .5f) / Splat * ChunkSize, origin.Y + (y + .5f) / Splat * ChunkSize);
                var (h, slope) = (Height(wx, wz), 1 - Normal(wx, wz).Y);
                var sand = Math.Clamp((-1.5f - h) / 1.5f, 0, 1);
                var rock = Math.Clamp((slope - .12f) / .12f, 0, 1);
                var dirt = Math.Clamp((h - 4) / 3, 0, 1) * (1 - rock);
                var grass = Math.Max(0, 1 - sand - rock - dirt);
                weights[y * Splat + x] = new Vector4(sand, grass, rock, dirt) / Math.Max(1e-4f, sand + grass + rock + dirt);
            }
        return weights;
    }

    private static Material Layered(Vector4[] weights, (Texture BaseColor, Texture Normal, byte[] Pixels)[] layers, float[] roughness, string name)
    {
        var rgba = new byte[Splat * Splat * 4];
        for (var i = 0; i < weights.Length; i++)
            (rgba[i * 4], rgba[i * 4 + 1], rgba[i * 4 + 2], rgba[i * 4 + 3]) = (Byte(weights[i].X), Byte(weights[i].Y), Byte(weights[i].Z), Byte(weights[i].W));
        var splat = new Texture
        {
            Name = name + " splat", Image = Image.FromRgba(Splat, Splat, rgba, name + " splat"),
            Sampler = new Sampler { WrapS = TextureWrap.ClampToEdge, WrapT = TextureWrap.ClampToEdge }
        };
        var terrain = new TerrainLayers { Splat = new TextureReference { Texture = splat }, HeightBlend = .25f };
        for (var i = 0; i < layers.Length; i++)
            terrain.Layers.Add(new TerrainLayer
            {
                BaseColor = new TextureReference { Texture = layers[i].BaseColor },
                Normal = new TextureReference { Texture = layers[i].Normal },
                Roughness = roughness[i], Scale = new Vector2(Repeats),
                HeightOffset = i == 2 ? .15f : 0 // rock pokes through
            });
        return new Material { Name = name, MetallicFactor = 0, Terrain = terrain };
    }

    // The CPU composition the terrain material replaces: every layer repeated over a 512-texel image, blended by the
    // bilinearly sampled splat weights.
    private static Material Bake(Vector4[] weights, (Texture BaseColor, Texture Normal, byte[] Pixels)[] layers, string name)
    {
        var sources = layers.Select(l => Linear(l.Pixels)).ToArray();
        var rgba = new byte[Composed * Composed * 4];
        for (var y = 0; y < Composed; y++)
            for (var x = 0; x < Composed; x++)
            {
                var w = SampleWeights(weights, (x + .5f) / Composed, (y + .5f) / Composed);
                var color = Vector3.Zero;
                for (var l = 0; l < sources.Length; l++)
                {
                    var tx = (int)((x + .5f) / Composed * Repeats * TerrainTextures.Size) % TerrainTextures.Size;
                    var ty = (int)((y + .5f) / Composed * Repeats * TerrainTextures.Size) % TerrainTextures.Size;
                    color += sources[l][ty * TerrainTextures.Size + tx] * w[l];
                }
                var i = (y * Composed + x) * 4;
                (rgba[i], rgba[i + 1], rgba[i + 2], rgba[i + 3]) = (Encode(color.X), Encode(color.Y), Encode(color.Z), 255);
            }
        var texture = new Texture { Name = name, Image = Image.FromRgba(Composed, Composed, rgba, name) };
        return new Material { Name = name, MetallicFactor = 0, RoughnessFactor = .88f, BaseColorTexture = new TextureReference { Texture = texture } };
    }

    private static Vector3[] Linear(byte[] rgba)
    {
        var pixels = new Vector3[rgba.Length / 4];
        for (var i = 0; i < pixels.Length; i++)
            pixels[i] = new Vector3(TerrainTextures.Linear(rgba[i * 4]), TerrainTextures.Linear(rgba[i * 4 + 1]), TerrainTextures.Linear(rgba[i * 4 + 2]));
        return pixels;
    }

    private static Vector4 SampleWeights(Vector4[] weights, float u, float v)
    {
        var (x, y) = (Math.Clamp(u * Splat - .5f, 0, Splat - 1), Math.Clamp(v * Splat - .5f, 0, Splat - 1));
        var (x0, y0) = ((int)x, (int)y);
        var (x1, y1) = (Math.Min(x0 + 1, Splat - 1), Math.Min(y0 + 1, Splat - 1));
        var top = Vector4.Lerp(weights[y0 * Splat + x0], weights[y0 * Splat + x1], x - x0);
        var bottom = Vector4.Lerp(weights[y1 * Splat + x0], weights[y1 * Splat + x1], x - x0);
        return Vector4.Lerp(top, bottom, y - y0);
    }

    private static MeshPrimitive Heightfield(Vector2 origin, Material material)
    {
        var primitive = MeshBuilder.Grid(ChunkSize, ChunkSize, Segments, material);
        var positions = primitive.Positions;
        var normals = primitive.Normals!;
        for (var i = 0; i < positions.Length; i++)
        {
            var (x, z) = (positions[i].X + origin.X + ChunkSize / 2, positions[i].Z + origin.Y + ChunkSize / 2);
            positions[i] = new Vector3(x, Height(x, z), z);
            normals[i] = Normal(x, z);
        }
        return primitive;
    }

    private static byte Byte(float v) => (byte)Math.Clamp(MathF.Round(v * 255), 0, 255);
    private static byte Encode(float linear) => Byte(linear <= .0031308f ? linear * 12.92f : 1.055f * MathF.Pow(Math.Clamp(linear, 0, 1), 1 / 2.4f) - .055f);
}

using System.Numerics;
using System.Runtime.InteropServices;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.Babylon;

// Wire format sent to sufficit-graphics-babylon.js. Arrays travel as byte[] (Uint8Array in JS).
internal static partial class BabylonPayload
{
    private static byte[] Bytes<T>(T[] values) where T : unmanaged => MemoryMarshal.AsBytes(values.AsSpan()).ToArray();

    // Skeleton root: the declared one, otherwise the deepest common ancestor of all joints (inclusive).
    internal static Node? SkeletonRoot(Skin skin)
    {
        if (skin.Skeleton is { } declared) return declared;
        if (skin.Joints.Count == 0) return null;
        List<Node> Chain(Node n) { var list = new List<Node>(); for (var x = n; x is not null; x = x.Parent) list.Insert(0, x); return list; }
        var common = Chain(skin.Joints[0]);
        foreach (var joint in skin.Joints.Skip(1))
        {
            var chain = Chain(joint);
            var i = 0;
            while (i < common.Count && i < chain.Count && ReferenceEquals(common[i], chain[i])) i++;
            common = common.Take(i).ToList();
        }
        return common.Count > 0 ? common[^1] : null;
    }
}

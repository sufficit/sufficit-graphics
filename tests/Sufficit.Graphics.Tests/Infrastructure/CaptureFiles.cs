using System.Buffers.Binary;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

/// <summary>Frame capture files as older library versions wrote them.</summary>
internal static class CaptureFiles
{
    // Magic (8), version, sample count, shadow map size (int32 each): the version 3 module variant (int32 taps, byte f16) follows.
    private const int Variant = 20, VariantLength = 5;

    /// <summary>A version 3 file rewritten as version 2 (C18 to C25): the same records without the shader module variant.</summary>
    internal static byte[] ToVersion2(byte[] version3)
    {
        Assert.Equal(FrameCapture.FormatVersion, BinaryPrimitives.ReadInt32LittleEndian(version3.AsSpan(8)));
        var old = new byte[version3.Length - VariantLength];
        version3.AsSpan(0, Variant).CopyTo(old);
        version3.AsSpan(Variant + VariantLength).CopyTo(old.AsSpan(Variant));
        BinaryPrimitives.WriteInt32LittleEndian(old.AsSpan(8), 2);
        return old;
    }
}

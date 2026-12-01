using WebGpuSharp;

namespace Sufficit.Graphics.WebGpu.Native;

internal sealed partial class NativeExecutor
{
    /// <summary>
    /// Size-dependent textures, the native stand-in for the canvas: scene depth, MSAA colour, HDR resolve, opaque copy,
    /// half-resolution mirror and bloom chain at the render size (<see cref="Width"/> x <see cref="Height"/>), and the
    /// display-encoded output that is read back at the output size.
    /// </summary>
    private sealed class RenderTarget(uint width, uint height, uint outputWidth, uint outputHeight, Texture depth, Texture? msaa, Texture hdr, Texture sceneColor, Texture reflection,
        Texture reflectionDepth, Texture bloom, Texture output)
    {
        internal uint Width { get; } = width;
        internal uint Height { get; } = height;
        internal uint OutputWidth { get; } = outputWidth;
        internal uint OutputHeight { get; } = outputHeight;
        internal Texture Depth { get; } = depth;
        internal Texture? Msaa { get; } = msaa;
        internal Texture Hdr { get; } = hdr;
        internal Texture SceneColor { get; } = sceneColor;
        internal Texture Reflection { get; } = reflection;
        internal Texture ReflectionDepth { get; } = reflectionDepth;
        internal Texture Bloom { get; } = bloom;
        internal Texture Output { get; } = output;

        internal void Destroy()
        {
            foreach (var texture in new[] { Depth, Msaa, Hdr, SceneColor, Reflection, ReflectionDepth, Bloom, Output }) texture?.Destroy();
        }
    }
}

namespace Sufficit.Graphics.WebGpu;

/// <summary>Record kinds of a <see cref="FrameCapture"/> (one byte each in the file; stable values).</summary>
internal enum FrameCaptureCommand : byte
{
    /// <summary>End of the records.</summary>
    End = 0,
    /// <summary><c>createTexture</c>: id, encoded data, MIME type, sRGB, wrap S and T, nearest, decode width and height.</summary>
    Texture = 1,
    /// <summary><c>createMaterial</c>: id, uniform block, texture ids.</summary>
    Material = 2,
    /// <summary><c>createMesh</c>: id, seven vertex streams, indices, index count.</summary>
    Mesh = 3,
    /// <summary><c>createMorph</c>: the morph delta buffer.</summary>
    Morph = 4,
    /// <summary><c>createPipeline</c>: id, blend, cull, topology, mask, overdraw, material shader features.</summary>
    Pipeline = 5,
    /// <summary><c>release</c>: mesh, material and texture ids.</summary>
    Release = 6,
    /// <summary><c>clear</c>: every resource goes (a load).</summary>
    Clear = 7,
    /// <summary><c>createEnvironment</c>: the prepared environment (<see cref="EnvironmentUpload"/> without the irradiance, which the globals carry).</summary>
    Environment = 8,
    /// <summary><c>clearEnvironment</c>.</summary>
    ClearEnvironment = 9,
    /// <summary>One frame: width, height, whether it carries every object slot, and the packet.</summary>
    Frame = 10,
    /// <summary><c>updateTexture</c>: id, texels, MIME type, width and height (a raw image edited in place, C34).</summary>
    TextureUpdate = 11,
}

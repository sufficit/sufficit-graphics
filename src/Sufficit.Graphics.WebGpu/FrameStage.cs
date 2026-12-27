namespace Sufficit.Graphics.WebGpu;

/// <summary>The stages <see cref="FrameBuildClock"/> tells apart while a frame packet is built.</summary>
internal enum FrameStage { Scene, Collect, Objects, Culling, Shadows, Lights, Packet, World }

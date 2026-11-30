namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// How the GPU resources are built for the current <see cref="DebugView"/>. Most views only change a globals word; these
/// two need different buffers or pipelines, so a renderer whose resources were built for another mode loads them again
/// (keeping the scene, the camera and the environment).
/// </summary>
internal enum DebugGeometry
{
    /// <summary>Indexed meshes and the normal pipelines.</summary>
    None = 0,
    /// <summary>Triangle meshes without shared vertices: vertex i is corner i % 3 of its triangle (<see cref="DebugView.Wireframe"/>).</summary>
    Wireframe = 1,
    /// <summary>Additive pipelines without depth test or writes (<see cref="DebugView.Overdraw"/>).</summary>
    Overdraw = 2,
}

using WebGpuSharp;
using WebGpuSharp.FFI;

namespace Sufficit.Graphics.WebGpu.Native;

public sealed partial class NativeRenderer
{
    private static readonly TextureFormat[] PresentableFormats = [TextureFormat.BGRA8Unorm, TextureFormat.RGBA8Unorm];
    private readonly Surface? _surface;
    private readonly TextureFormat _surfaceFormat;
    private (int Width, int Height) _configured;

    // Tests present into a texture that stands in for a surface (CI has no window).
    internal NativeExecutor Executor => _executor;
    internal Device Device => _device;

    /// <summary>
    /// Creates a renderer that presents into a window (see <see cref="Present"/>). The adapter is chosen to be compatible
    /// with that window's surface; <see cref="Render"/> still reads images back offscreen.
    /// </summary>
    /// <param name="window">Platform handles from the application's windowing library.</param>
    /// <param name="options">Renderer options; <see cref="NativeRendererOptions.VSync"/> picks the present mode.</param>
    /// <exception cref="NativeGpuUnavailableException">No native WebGPU library, no surface or no compatible adapter.</exception>
    public static NativeRenderer CreateForWindow(NativeWindowHandle window, NativeRendererOptions? options = null) => Create(options, window);

    /// <summary>Creates a renderer for a window, or answers why none is available.</summary>
    public static bool TryCreateForWindow(NativeWindowHandle window, out NativeRenderer? renderer, out string? reason, NativeRendererOptions? options = null)
    {
        try
        {
            renderer = CreateForWindow(window, options);
            reason = null;
            return true;
        }
        catch (NativeGpuUnavailableException e)
        {
            (renderer, reason) = (null, e.Message);
            return false;
        }
    }

    /// <summary>
    /// Renders a frame into the window and presents it. Call it once per frame with the window's size in pixels; the
    /// surface is configured again when that size changes.
    /// </summary>
    /// <param name="width">Drawable width in pixels (not the logical window size on high-density displays).</param>
    /// <param name="height">Drawable height in pixels.</param>
    /// <param name="seconds">Elapsed time for the weather (wind, rain).</param>
    /// <returns>False when nothing was presented: a minimised window, or a surface that was outdated or lost and is
    /// reconfigured for the next call.</returns>
    public bool Present(int width, int height, double seconds = 0)
    {
        var surface = _surface ?? throw new InvalidOperationException("This renderer has no window: create it with CreateForWindow.");
        if (width <= 0 || height <= 0) return false;
        if (_configured != (width, height)) Configure(surface, width, height);
        var current = surface.GetCurrentTexture();
        if (current.Status is not (SurfaceGetCurrentTextureStatus.SuccessOptimal or SurfaceGetCurrentTextureStatus.SuccessSuboptimal) || current.Texture is not { } texture)
        {
            // Outdated or lost (a resize the compositor saw first): configure again next time.
            _configured = default;
            return false;
        }
        // A window keeps drawing while new pipeline variants compile in the background.
        _executor.ExactPipelines = false;
        Frame(width, height, seconds, () => _executor.Present(texture.CreateView(), _surfaceFormat));
        surface.Present();
        if (current.Status == SurfaceGetCurrentTextureStatus.SuccessSuboptimal) _configured = default;
        _executor.ReportRenderScale(_appliedRenderScale);
        return true;
    }

    private void Configure(Surface surface, int width, int height)
    {
        var capabilities = surface.GetCapabilities(_adapter);
        var mode = PresentMode.Fifo;
        if (!_options.VSync && capabilities is not null)
        {
            var modes = capabilities.PresentModes;
            foreach (var candidate in new[] { PresentMode.Mailbox, PresentMode.Immediate })
                if (modes.Contains(candidate)) { mode = candidate; break; }
        }
        var configuration = new SurfaceConfiguration
        {
            Device = _device, Format = _surfaceFormat, Usage = TextureUsage.RenderAttachment, AlphaMode = CompositeAlphaMode.Auto,
            Width = (uint)width, Height = (uint)height, PresentMode = mode
        };
        PushScopes();
        try { surface.Configure(in configuration); }
        finally { PopScopes(); }
        _configured = (width, height);
    }

    // The output pass writes display-encoded values, so the surface takes a plain 8-bit format, never an sRGB one.
    private static TextureFormat SurfaceFormat(Surface surface, Adapter adapter)
    {
        var capabilities = surface.GetCapabilities(adapter)
            ?? throw new NativeGpuUnavailableException("The adapter reports no capabilities for the window surface.");
        var formats = capabilities.Formats;
        foreach (var format in PresentableFormats)
            if (formats.Contains(format)) return format;
        throw new NativeGpuUnavailableException($"The window surface offers no 8-bit unorm format ({string.Join(", ", formats.ToArray())}).");
    }

    private static unsafe Surface CreateSurface(Instance instance, NativeWindowHandle window)
    {
        Surface? surface;
        switch (window.System)
        {
            case NativeWindowSystem.Win32:
                var win32 = new SurfaceSourceWindowsHWNDFFI
                {
                    Chain = new ChainedStruct { SType = SType.SurfaceSourceWindowsHWND }, Hinstance = (void*)window.Display, Hwnd = (void*)window.Window
                };
                surface = instance.CreateSurface(new SurfaceDescriptor(ref win32));
                break;
            case NativeWindowSystem.Xlib:
                var xlib = new SurfaceSourceXlibWindowFFI
                {
                    Chain = new ChainedStruct { SType = SType.SurfaceSourceXlibWindow }, Display = (void*)window.Display, Window = (ulong)window.Window
                };
                surface = instance.CreateSurface(new SurfaceDescriptor(ref xlib));
                break;
            case NativeWindowSystem.Wayland:
                var wayland = new SurfaceSourceWaylandSurfaceFFI
                {
                    Chain = new ChainedStruct { SType = SType.SurfaceSourceWaylandSurface }, Display = (void*)window.Display, Surface = (void*)window.Window
                };
                surface = instance.CreateSurface(new SurfaceDescriptor(ref wayland));
                break;
            case NativeWindowSystem.MetalLayer:
                var metal = new SurfaceSourceMetalLayerFFI { Chain = new ChainedStruct { SType = SType.SurfaceSourceMetalLayer }, Layer = (void*)window.Window };
                surface = instance.CreateSurface(new SurfaceDescriptor(ref metal));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(window), window.System, "Unknown windowing system.");
        }
        return surface ?? throw new NativeGpuUnavailableException($"Dawn could not create a {window.System} surface for the window.");
    }
}

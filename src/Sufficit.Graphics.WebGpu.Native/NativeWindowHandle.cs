namespace Sufficit.Graphics.WebGpu.Native;

/// <summary>
/// Platform handles of a window that <see cref="NativeRenderer.CreateForWindow"/> presents into. The package does not
/// create windows: take the handles from the windowing library of the application (SDL, GLFW, WinForms, WPF, Avalonia).
/// </summary>
/// <param name="System">Windowing system the handles belong to.</param>
/// <param name="Display">Win32 <c>HINSTANCE</c>, Xlib <c>Display*</c> or Wayland <c>wl_display*</c>; unused for a Metal layer.</param>
/// <param name="Window">Win32 <c>HWND</c>, Xlib window id, Wayland <c>wl_surface*</c> or <c>CAMetalLayer*</c>.</param>
public readonly record struct NativeWindowHandle(NativeWindowSystem System, nint Display, nint Window)
{
    /// <summary>A Win32 window.</summary>
    public static NativeWindowHandle FromWin32(nint instance, nint hwnd) => new(NativeWindowSystem.Win32, instance, hwnd);

    /// <summary>An X11 window, through Xlib.</summary>
    public static NativeWindowHandle FromXlib(nint display, ulong window) => new(NativeWindowSystem.Xlib, display, (nint)window);

    /// <summary>A Wayland surface.</summary>
    public static NativeWindowHandle FromWayland(nint display, nint surface) => new(NativeWindowSystem.Wayland, display, surface);

    /// <summary>A Core Animation Metal layer (macOS and iOS).</summary>
    public static NativeWindowHandle FromMetalLayer(nint layer) => new(NativeWindowSystem.MetalLayer, 0, layer);
}

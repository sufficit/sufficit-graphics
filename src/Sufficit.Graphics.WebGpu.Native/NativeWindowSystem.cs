namespace Sufficit.Graphics.WebGpu.Native;

/// <summary>Windowing system of a <see cref="NativeWindowHandle"/>.</summary>
public enum NativeWindowSystem
{
    /// <summary>Win32: an <c>HINSTANCE</c> and an <c>HWND</c>.</summary>
    Win32,
    /// <summary>X11 through Xlib: a <c>Display*</c> and a <c>Window</c> id.</summary>
    Xlib,
    /// <summary>Wayland: a <c>wl_display*</c> and a <c>wl_surface*</c>.</summary>
    Wayland,
    /// <summary>macOS or iOS: a <c>CAMetalLayer*</c> (for example from <c>SDL_Metal_GetLayer</c>).</summary>
    MetalLayer
}

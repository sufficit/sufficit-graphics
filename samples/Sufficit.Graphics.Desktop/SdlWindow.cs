using SDL;
using Sufficit.Graphics.WebGpu.Native;
using static SDL.SDL3;

namespace Sufficit.Graphics.Desktop;

/// <summary>
/// An SDL3 window and the platform handles the native renderer presents into (Win32, X11, Wayland or a Metal layer).
/// </summary>
internal sealed unsafe class SdlWindow : IDisposable
{
    private readonly SDL_Window* _window;
    private readonly nint _metalView;

    internal SdlWindow(string title, int width, int height)
    {
        if (!SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO)) throw new InvalidOperationException($"SDL_Init failed: {SDL_GetError()}");
        var flags = SDL_WindowFlags.SDL_WINDOW_RESIZABLE | SDL_WindowFlags.SDL_WINDOW_HIGH_PIXEL_DENSITY;
        if (OperatingSystem.IsMacOS()) flags |= SDL_WindowFlags.SDL_WINDOW_METAL;
        _window = SDL_CreateWindow(title, width, height, flags);
        if (_window is null) throw new InvalidOperationException($"SDL_CreateWindow failed: {SDL_GetError()}");
        Driver = SDL_GetCurrentVideoDriver() ?? "unknown";
        var properties = SDL_GetWindowProperties(_window);
        switch (Driver)
        {
            case "windows":
                Handle = NativeWindowHandle.FromWin32(SDL_GetPointerProperty(properties, SDL_PROP_WINDOW_WIN32_INSTANCE_POINTER, 0),
                    SDL_GetPointerProperty(properties, SDL_PROP_WINDOW_WIN32_HWND_POINTER, 0));
                break;
            case "x11":
                Handle = NativeWindowHandle.FromXlib(SDL_GetPointerProperty(properties, SDL_PROP_WINDOW_X11_DISPLAY_POINTER, 0),
                    (ulong)SDL_GetNumberProperty(properties, SDL_PROP_WINDOW_X11_WINDOW_NUMBER, 0));
                break;
            case "wayland":
                Handle = NativeWindowHandle.FromWayland(SDL_GetPointerProperty(properties, SDL_PROP_WINDOW_WAYLAND_DISPLAY_POINTER, 0),
                    SDL_GetPointerProperty(properties, SDL_PROP_WINDOW_WAYLAND_SURFACE_POINTER, 0));
                break;
            case "cocoa":
                // SDL creates the CAMetalLayer-backed view; Dawn presents into the layer.
                _metalView = SDL_Metal_CreateView(_window);
                Handle = NativeWindowHandle.FromMetalLayer(SDL_Metal_GetLayer(_metalView));
                break;
            default:
                throw new PlatformNotSupportedException($"SDL video driver '{Driver}' has no WebGPU surface type.");
        }
    }

    /// <summary>SDL video driver in use: windows, x11, wayland or cocoa.</summary>
    internal string Driver { get; }

    internal NativeWindowHandle Handle { get; }

    /// <summary>Drawable size in pixels (larger than the logical size on high-density displays).</summary>
    internal (int Width, int Height) PixelSize
    {
        get
        {
            int width, height;
            SDL_GetWindowSizeInPixels(_window, &width, &height);
            return (width, height);
        }
    }

    internal string Title { set => SDL_SetWindowTitle(_window, value); }

    /// <summary>Ratio of pixels to logical units: SDL reports mouse motion in logical units.</summary>
    internal float PixelDensity => SDL_GetWindowPixelDensity(_window);

    internal static bool Poll(out SDL_Event e)
    {
        SDL_Event local;
        var any = SDL_PollEvent(&local);
        e = local;
        return any;
    }

    public void Dispose()
    {
        if (_metalView != 0) SDL_Metal_DestroyView(_metalView);
        SDL_DestroyWindow(_window);
        SDL_Quit();
    }
}

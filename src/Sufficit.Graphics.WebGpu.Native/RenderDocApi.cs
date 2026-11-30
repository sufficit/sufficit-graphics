using System.Runtime.InteropServices;

namespace Sufficit.Graphics.WebGpu.Native;

/// <summary>
/// The few functions of RenderDoc's in-application API (<c>renderdoc_app.h</c>, API 1.1.2) that frame capture needs. It is
/// found only when RenderDoc is already in the process (the application was launched or injected by RenderDoc) or when
/// <see cref="NativeRendererOptions.RenderDocLibrary"/> names the library, which must then be loaded before the WebGPU
/// instance so that RenderDoc can hook Vulkan, Direct3D 12 or Metal. Without it every call answers "not available".
/// </summary>
internal sealed unsafe class RenderDocApi
{
    private const int Version = 10102;
    // Indices of the function pointers in RENDERDOC_API_1_1_2.
    private const int SetCaptureFilePathTemplateIndex = 11, GetNumCapturesIndex = 13, GetCaptureIndex = 14, StartFrameCaptureIndex = 19, EndFrameCaptureIndex = 21;
    private readonly void** _functions;

    private RenderDocApi(void** functions) => _functions = functions;

    /// <summary>Finds RenderDoc: the given library, or one already loaded in the process. Null with a reason otherwise.</summary>
    internal static RenderDocApi? Find(string? library, out string? reason)
    {
        reason = null;
        var handle = IntPtr.Zero;
        if (library is not null)
        {
            if (!NativeLibrary.TryLoad(library, out handle)) { reason = $"RenderDoc could not be loaded from {library}."; return null; }
        }
        else if (OperatingSystem.IsWindows()) handle = GetModuleHandleW("renderdoc.dll");
        else if (OperatingSystem.IsLinux()) handle = LoadedOnLinux("librenderdoc.so");
        if (handle == IntPtr.Zero)
        {
            reason = "RenderDoc is not loaded in this process (launch the application from RenderDoc, or set NativeRendererOptions.RenderDocLibrary).";
            return null;
        }
        if (!NativeLibrary.TryGetExport(handle, "RENDERDOC_GetAPI", out var getApi)) { reason = "The library has no RENDERDOC_GetAPI."; return null; }
        void* api = null;
        if (((delegate* unmanaged<int, void**, int>)getApi)(Version, &api) != 1 || api is null) { reason = "RenderDoc refused API version 1.1.2."; return null; }
        return new RenderDocApi((void**)api);
    }

    /// <summary>Where captures go: a path prefix, to which RenderDoc appends the frame number and <c>.rdc</c>.</summary>
    internal void SetCaptureFilePathTemplate(string template)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(template + "\0");
        fixed (byte* text = bytes) ((delegate* unmanaged<byte*, void>)_functions[SetCaptureFilePathTemplateIndex])(text);
    }

    internal void StartFrameCapture() => ((delegate* unmanaged<void*, void*, void>)_functions[StartFrameCaptureIndex])(null, null);

    internal bool EndFrameCapture() => ((delegate* unmanaged<void*, void*, uint>)_functions[EndFrameCaptureIndex])(null, null) == 1;

    /// <summary>Path of the most recent capture, or null.</summary>
    internal string? LastCapture()
    {
        var count = ((delegate* unmanaged<uint>)_functions[GetNumCapturesIndex])();
        if (count == 0) return null;
        var get = (delegate* unmanaged<uint, byte*, uint*, ulong*, uint>)_functions[GetCaptureIndex];
        uint length = 0;
        if (get(count - 1, null, &length, null) != 1 || length == 0) return null;
        var buffer = new byte[length];
        fixed (byte* path = buffer) get(count - 1, path, &length, null);
        return System.Text.Encoding.UTF8.GetString(buffer, 0, (int)Math.Max(0, length - 1)).TrimEnd('\0');
    }

    private const int RtldNow = 2, RtldNoLoad = 4;

    // dlopen with RTLD_NOLOAD answers a library only when the process already has it (glibc 2.34 moved dlopen into libc).
    private static IntPtr LoadedOnLinux(string name)
    {
        try { return DlopenLibc(name, RtldNow | RtldNoLoad); }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
        try { return DlopenLibdl(name, RtldNow | RtldNoLoad); }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return IntPtr.Zero; }
    }

    [DllImport("libc.so.6", EntryPoint = "dlopen")]
    private static extern IntPtr DlopenLibc(string file, int mode);

    [DllImport("libdl.so.2", EntryPoint = "dlopen")]
    private static extern IntPtr DlopenLibdl(string file, int mode);

    [DllImport("kernel32", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string name);
}

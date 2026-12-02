# Upstream issue draft: WebGPUSharp never invokes `DeviceDescriptor.UncapturedErrorCallback`

Status: filed on 2026-11-30 as <https://github.com/EmilSV/WebGPUSharp/issues/2>, together with the device-lost callback
(same cause), plus <https://github.com/EmilSV/WebGPUSharp/issues/3> for the mapped-range units (C13c8 in
[foundations and formats](../activities/202611301355-foundations-and-formats.md); open items in [PLAN-GRAPHICS.md](../PLAN-GRAPHICS.md#pending)). This file is the original draft. When a release fixes it, `NativeRenderer` can
report uncaptured errors through the callback and keep error scopes only where it wants to attribute errors to a step.

---

**Title:** `UncapturedErrorCallback` is never called: the native trampoline casts the user data to the wrong delegate type

**Versions**

- WebGPUSharp 0.5.8 (NuGet, 2026-10-16), with the Dawn binaries it ships; the same code is on `main` at `8c15946f6b`
  (`src/Adapter.cs`, last changed 2026-05-17).
- .NET 10.0.10, Linux x64 (Ubuntu 26.04), Dawn on Vulkan (Mesa RADV 26.0.8 and lavapipe). The code path is
  platform independent.

**Repro**

```csharp
using WebGpuSharp;
using WebGpuSharp.Marshalling;

var instance = WebGPU.CreateInstance()!;
var adapter = instance.RequestAdapterSync(new RequestAdapterOptions { CompatibleSurface = null! });
var uncaptured = new List<string>();
var device = adapter.RequestDeviceSync(new DeviceDescriptor
{
    UncapturedErrorCallback = (type, message) => uncaptured.Add($"{type}: {System.Text.Encoding.UTF8.GetString(message)}")
});

// An invalid buffer outside any error scope: MapRead may only be combined with CopyDst.
device.CreateBuffer(new BufferDescriptor { Size = 16, Usage = BufferUsage.MapRead | BufferUsage.Storage });
device.GetQueue().OnSubmittedWorkSync();
WebGPUMarshal.GetHandle(instance).ProcessEvents();
Thread.Sleep(200);
WebGPUMarshal.GetHandle(instance).ProcessEvents();
Console.WriteLine($"uncaptured callback calls: {uncaptured.Count}");

// The same error inside an error scope is reported.
device.PushErrorScope(ErrorFilter.Validation);
device.CreateBuffer(new BufferDescriptor { Size = 16, Usage = BufferUsage.MapRead | BufferUsage.Storage });
var (type, message) = device.PopErrorScopeSync();
Console.WriteLine($"error scope: {type}: {message.Split('\n')[0]}");
```

**Expected**

```
uncaptured callback calls: 1
error scope: Validation: Buffer usages (BufferUsage::(MapRead|Storage)) is invalid. ...
```

**Actual**

```
uncaptured callback calls: 0
error scope: Validation: Buffer usages (BufferUsage::(MapRead|Storage)) is invalid. If a buffer usage contains BufferUsage::MapRead the only other allowed usage is BufferUsage::CopyDst.
```

Dawn does raise the error (the error scope sees it, and nothing is logged to stderr because a callback is
registered), but the managed callback never runs.

**Cause**

`DeviceDescriptor.UncapturedErrorCallback` is an `Action<ErrorType, ReadOnlySpan<byte>>`, and `Adapter.RequestDevice`
stores that delegate as `Userdata1` of `UncapturedErrorCallbackInfo`. The trampoline `DeviceErrorFunctions.DelegateCallback`
(`src/Adapter.cs`, around line 437) reads it back as a different type:

```csharp
var callback = (Action<DeviceHandle, ErrorType, ReadOnlySpan<byte>>?)GetObjectFromUserData(userdata);
```

The cast throws `InvalidCastException`, which the surrounding `catch { }` swallows ("avoid crashing native code"), so
every uncaptured error is dropped silently.

**Suggested fix**

Cast to the public type and drop the device argument when invoking it (or change the public field to the three-argument
delegate, which would be a breaking change):

```csharp
var callback = (Action<ErrorType, ReadOnlySpan<byte>>?)GetObjectFromUserData(userdata);
// ...
callback(type, arraySegment.AsSpan());
```

A regression test such as the repro above would catch it. It may also be worth reporting exceptions from callback
trampolines somewhere (a debug log or `Debug.Fail`) instead of swallowing them, since a type mismatch there is otherwise
invisible.

**Workaround**

Wrap GPU work in `PushErrorScope` / `PopErrorScopeSync` for the validation, out-of-memory and internal filters, which
is what our renderer does.

**AI assistance disclosure**

This report was investigated and written with the help of an AI assistant (Anthropic Claude, model `claude-opus-5-5`)
working for the Sufficit.Graphics maintainers: it wrote and ran the repro on our machine and read the WebGPUSharp source
to locate the cast. The maintainer reviewed the text before filing.

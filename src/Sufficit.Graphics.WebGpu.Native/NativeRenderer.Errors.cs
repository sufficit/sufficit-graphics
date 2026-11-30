using WebGpuSharp;

namespace Sufficit.Graphics.WebGpu.Native;

public sealed partial class NativeRenderer
{
    private static readonly ErrorFilter[] Filters = [ErrorFilter.Validation, ErrorFilter.OutOfMemory, ErrorFilter.Internal];

    // Runs GPU work inside error scopes and records what they caught. Dawn's uncaptured-error callback does not reach
    // managed code through WebGPUSharp 0.5.8, so scopes are the reliable way to see validation errors.
    private void Scoped(Action work)
    {
        PushScopes();
        try { work(); }
        finally { PopScopes(); }
    }

    private void PushScopes()
    {
        foreach (var filter in Filters) _device.PushErrorScope(filter);
    }

    private void PopScopes()
    {
        for (var i = Filters.Length - 1; i >= 0; i--)
        {
            var (type, message) = _device.PopErrorScopeSync();
            if (type != ErrorType.NoError) _log.Report(NativeDiagnosticFacts.Scope(type, message));
        }
    }
}

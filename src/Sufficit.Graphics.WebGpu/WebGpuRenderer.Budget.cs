namespace Sufficit.Graphics.WebGpu;

public sealed partial class WebGpuRenderer
{
    private readonly GpuMemoryBudget _budget = new(WebGpuDiagnosticSource.Browser);
    // The first frames after a load allocate the shadow arrays they use: check once more then.
    private int _budgetFrames;

    // Compares the estimate with WebGpuViewOptions.MemoryBudget (an estimate walks the resource lists: only after uploads,
    // size changes, the first frame of a load and statistics reads).
    private void CheckBudget()
    {
        if (_options.MemoryBudget is not > 0) return;
        if (_budget.Check(Memory, _options.MemoryBudget) is { } diagnostic) Report(diagnostic);
    }

    // Records the canvas size of a frame; a new size (or the second frame after a load) triggers a budget check.
    private void SetSize(int width, int height)
    {
        var changed = _size != (width, height);
        (_aspect, _size) = (height > 0 ? (float)width / height : 1, (width, height));
        if (changed || ++_budgetFrames == 2) CheckBudget();
    }
}

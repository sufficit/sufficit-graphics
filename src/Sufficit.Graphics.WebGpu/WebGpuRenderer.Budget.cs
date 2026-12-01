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

    // Records the size of a frame: the canvas aspect for the camera and the size of the render targets (the canvas's, or
    // the dynamic resolution's); a new target size (or the second frame after a load) triggers a budget check. Returns
    // the render size for header words 43 and 44, (0, 0) when it is the canvas size. canvasScale is the canvas backing
    // store's scale the executor applied (header word 45 of an earlier packet asked for it).
    private (int Width, int Height) SetSize(double seconds, int width, int height, double canvasScale)
    {
        _aspect = height > 0 ? (float)width / height : 1;
        var size = _scale.Next(seconds, width, height, canvasScale);
        var changed = _size != size;
        _size = size;
        if (changed || ++_budgetFrames == 2) CheckBudget();
        return size == (width, height) ? default : size;
    }
}

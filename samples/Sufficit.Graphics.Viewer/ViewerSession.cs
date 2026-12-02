using Sufficit.Graphics.Animation;
using Sufficit.Graphics.Physics;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Viewer;

/// <summary>
/// What the viewer shows and how it reacts, shared by the main-thread page (<c>Pages/Index.razor</c>) and the worker host
/// (<see cref="ViewerWorker"/>, <c>worker=1</c>): the scene chosen by the query (a demo or a model), the lighting and camera
/// options applied to the renderer, the per-frame update of the demos and the status line. The page and the worker differ
/// only in where the renderer runs and how the status reaches the footer.
/// </summary>
internal sealed partial class ViewerSession
{
    /// <summary>The balance demo's profiles, in the order of the profile list.</summary>
    public static readonly BalanceProfile[] Profiles = [BalanceProfile.Normal, BalanceProfile.Drunk, BalanceProfile.Focused, BalanceProfile.Fatigued];

    private readonly Random _random = new(3);
    private double _statusClock;
    private int _clipIndex;
    // daycycle=<seconds per day>: the sky's clock runs this fast.
    private double _dayLength;

    /// <summary>The page's query (see <see cref="ViewerOptions.ParseQuery"/>); demos add defaults to it (<c>envint</c>).</summary>
    public Dictionary<string, string> Query { get; set; } = [];

    /// <summary>The scene shown; a new instance is loaded again by the renderer.</summary>
    public Scene? Scene { get; private set; }

    /// <summary>The balance demo, when it is the scene.</summary>
    public BalanceDemo? Demo { get; private set; }

    /// <summary>The model's animation player.</summary>
    public AnimationPlayer Player { get; } = new();

    /// <summary>The renderer, once it exists (null again when WebGPU became unavailable).</summary>
    public WebGpuRenderer? Renderer { get; set; }

    /// <summary>demo=live.</summary>
    public LiveDemo? Live { get; private set; }

    /// <summary>demo=crowd.</summary>
    public CrowdDemo? Crowd { get; private set; }

    /// <summary>demo=lights.</summary>
    public LightsDemo? Lights { get; private set; }

    /// <summary>The status line (without an error).</summary>
    public string? Status { get; private set; }

    /// <summary>An error shown in place of the status line.</summary>
    public string? Error { get; set; }

    /// <summary>The last pick or annotation, shown at the end of the status line.</summary>
    public string? PickedText { get; private set; }

    /// <summary>The open annotation (annotations=1), or null.</summary>
    public Annotation? Note { get; private set; }

    /// <summary>The last renderer diagnostic, shown in the status line.</summary>
    public string? LastDiagnostic { get; private set; }

    /// <summary>The statistics read for the last status line.</summary>
    public WebGpuStats? LastStats { get; private set; }

    /// <summary>An environment (env=) is still downloading: the status line does not say "IBL ready" yet.</summary>
    public bool EnvironmentPending { get; private set; }

    /// <summary>Frame the camera on each loaded scene unless the query fixes it (radius=).</summary>
    public bool FrameOnLoad => !Query.ContainsKey("radius");

    /// <summary>The <see cref="Random"/> of the balance demo's nudges.</summary>
    public Random Random => _random;

    // Click to pick: the ray is cast in C# against the scene.
    /// <summary>A click on the canvas (<see cref="WebGpuRenderer.Picked"/>).</summary>
    public void Picked(PointerPick pick)
    {
        PickedText = pick.Hit is { } hit ? FormattableString.Invariant($"picked {hit.Node.Name ?? "(node)"} at {hit.Distance:0.00} m") : null;
        if (Live is not null && pick.Hit is { } shape) LiveDemo.Highlight(shape.Node);
    }

    // annotations=1: hotspots anchored on the model; a click opens its label.
    /// <summary>A click on an annotation's element: opens it, or closes it when it was open.</summary>
    public void AnnotationClicked(Annotation note)
    {
        Note = ReferenceEquals(note, Note) ? null : note;
        PickedText = Note is null ? null : $"annotation {Note.Name}";
    }

    // Renderer diagnostics (WGSL messages, validation errors, texture and frame failures): the console gets every one, the
    // status line the latest.
    /// <summary>A renderer diagnostic (<see cref="WebGpuRenderer.Diagnostic"/>).</summary>
    public void Diagnosed(WebGpuDiagnostic diagnostic)
    {
        Console.WriteLine($"Sufficit.Graphics diagnostic: {diagnostic}");
        LastDiagnostic = diagnostic.ToString();
    }

    /// <summary>The balance demo's profile by name.</summary>
    public string ProfileName
    {
        get => Demo?.Profile.Name ?? "normal";
        set { if (Demo is not null) Demo.Profile = Profiles.First(p => p.Name == value); }
    }

    /// <summary>The model's clip being played.</summary>
    public int ClipIndex
    {
        get => _clipIndex;
        set { _clipIndex = value; if (Scene is not null && value < Scene.Animations.Count) Player.Play(Scene.Animations[value], fadeSeconds: .25f); }
    }

    /// <summary>The model's material variant (-1: the default materials).</summary>
    public int VariantIndex
    {
        get => Scene?.ActiveVariant ?? -1;
        set { if (Scene is null) return; if (value < 0) Scene.ResetVariant(); else Scene.SelectVariant(value); }
    }

    /// <summary>The balance demo (the page's "Balance demo" button and the default scene).</summary>
    public void ShowDemo()
    {
        Demo = new BalanceDemo();
        Scene = Demo.Scene;
        Error = null;
    }

    /// <summary>WebGPU could not be used: no renderer, the message in place of the status line.</summary>
    public void Unavailable(WebGpuAvailability availability)
    {
        Renderer = null;
        Error = $"{availability.Message} {availability.Hint}";
    }
}

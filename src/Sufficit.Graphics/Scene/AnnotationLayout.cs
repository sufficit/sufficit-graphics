using System.Numerics;
using System.Runtime.CompilerServices;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics;

/// <summary>
/// Projects the annotations of a scene to the view every frame and decides which are shown. Pure C#, shared by every
/// renderer: the WebGPU view positions HTML with it, desktop applications can draw their own overlay.
/// <list type="bullet">
/// <item>Projection and the facing test (<see cref="Annotation.Normal"/>) run for every annotation every frame: a matrix
/// product and a dot product each.</item>
/// <item>Occlusion (<see cref="Annotation.Occlude"/>) is a segment test against the C# scene
/// (<see cref="Scene.IsOccluded"/>), which costs up to a pass over the triangles of the primitives the segment crosses.
/// It runs only for annotations whose anchor or the camera moved since their last test, at most
/// <see cref="OcclusionTestsPerFrame"/> per frame in turn, so a still view costs nothing and an orbiting one refreshes
/// each annotation within a few frames. Geometry that moves while the camera and the anchor stay still is noticed after
/// <see cref="Invalidate"/>.</item>
/// </list>
/// Steady frames allocate nothing: the arrays grow only when annotations are added.
/// </summary>
public sealed class AnnotationLayout
{
    private AnnotationPlacement[] _placements = [];
    private bool[] _occluded = [], _tested = [];
    private Vector3[] _testedEye = [], _testedAnchor = [];
    private int _count, _cursor;
    private readonly Dictionary<MeshPrimitive, BoundingBox> _bounds = new(ReferenceEqualityComparer.Instance);
    private readonly Func<MeshPrimitive, BoundingBox> _boundsOf;

    /// <summary>Creates a layout.</summary>
    public AnnotationLayout() => _boundsOf = Bounds;

    /// <summary>Occlusion tests run per frame at most (default 2); 0 turns occlusion off.</summary>
    public int OcclusionTestsPerFrame { get; set; } = 2;

    /// <summary>
    /// Part of the camera distance in front of the anchor that occlusion ignores (default 0.01), so the surface the
    /// anchor sits on does not hide it.
    /// </summary>
    public float OcclusionMargin { get; set; } = .01f;

    /// <summary>Placement of each annotation of the last <see cref="Update"/>, in the order of <see cref="Scene.Annotations"/>.</summary>
    public ReadOnlySpan<AnnotationPlacement> Placements => _placements.AsSpan(0, _count);

    /// <summary>Tests every annotation for occlusion again (after geometry moved while the camera stayed still).</summary>
    public void Invalidate()
    {
        Array.Clear(_tested);
        _bounds.Clear();
    }

    /// <summary>
    /// Projects <see cref="Scene.Annotations"/> of <paramref name="scene"/> with the camera matrices of the frame.
    /// Returns immediately when the scene has no annotations.
    /// </summary>
    /// <param name="scene">Scene that holds the annotations and the occluding geometry.</param>
    /// <param name="view">View matrix (row-vector convention, as <see cref="Matrix4x4.CreateLookAt"/>).</param>
    /// <param name="projection">Projection matrix; any depth convention, only X, Y and W are used.</param>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public ReadOnlySpan<AnnotationPlacement> Update(Scene scene, Matrix4x4 view, Matrix4x4 projection)
    {
        ArgumentNullException.ThrowIfNull(scene);
        var annotations = scene.Annotations;
        _count = annotations.Count;
        if (_count == 0) return [];
        Grow(_count);
        if (!Matrix4x4.Invert(view, out var cameraWorld)) return [];
        var eye = cameraWorld.Translation;
        var viewProjection = view * projection;
        for (var i = 0; i < _count; i++)
        {
            var annotation = annotations[i];
            _placements[i] = Place(annotation, viewProjection, eye, out var anchor);
            // Occlusion is judged only for what would otherwise show; a stale verdict is kept until its turn comes.
            if (_placements[i].Visibility != AnnotationVisibility.Visible || !annotation.Occlude || OcclusionTestsPerFrame <= 0) continue;
            if (_tested[i] && Settled(eye, _testedEye[i]) && Settled(anchor, _testedAnchor[i])) { if (_occluded[i]) Occlude(i); continue; }
            _tested[i] = false;
            _testedAnchor[i] = anchor;
            if (_occluded[i]) Occlude(i);
        }
        TestOcclusion(scene, eye);
        return Placements;
    }

    /// <summary>
    /// Projects one annotation: its view position and whether it is off screen or faces away. Occlusion is not tested.
    /// </summary>
    /// <param name="annotation">Annotation.</param>
    /// <param name="viewProjection">View times projection (row-vector convention).</param>
    /// <param name="eye">Camera position in world space.</param>
    /// <param name="anchor">World-space anchor.</param>
    public static AnnotationPlacement Place(Annotation annotation, Matrix4x4 viewProjection, Vector3 eye, out Vector3 anchor)
    {
        ArgumentNullException.ThrowIfNull(annotation);
        var world = annotation.Node?.WorldMatrix ?? Matrix4x4.Identity;
        anchor = Vector3.Transform(annotation.Position, world);
        var clip = Vector4.Transform(new Vector4(anchor, 1), viewProjection);
        if (!annotation.Visible || !(clip.W > 1e-6f)) return new AnnotationPlacement(0, 0, clip.W, AnnotationVisibility.Offscreen);
        var (x, y) = (clip.X / clip.W, clip.Y / clip.W);
        var placement = new AnnotationPlacement((x + 1) * .5f, (1 - y) * .5f, clip.W, AnnotationVisibility.Visible);
        if (x < -1 || x > 1 || y < -1 || y > 1) return placement with { Visibility = AnnotationVisibility.Offscreen };
        if (annotation.Normal is { } normal && Matrix4x4.Invert(world, out var inverse))
        {
            // Normals go through the inverse transpose (non-uniform scale).
            var outward = Vector3.TransformNormal(normal, Matrix4x4.Transpose(inverse));
            if (Vector3.Dot(outward, eye - anchor) <= 0) return placement with { Visibility = AnnotationVisibility.FacingAway };
        }
        return placement;
    }

    // Untested annotations in turn, starting after the last one tested, up to the budget.
    private void TestOcclusion(Scene scene, Vector3 eye)
    {
        var (budget, start) = (OcclusionTestsPerFrame, _cursor);
        for (var step = 0; step < _count && budget > 0; step++)
        {
            var i = (start + step) % _count;
            // Candidates are on screen and facing the camera: shown, or hidden by a verdict that is now stale.
            var visibility = _placements[i].Visibility;
            if (_tested[i] || visibility is not (AnnotationVisibility.Visible or AnnotationVisibility.Occluded) || !scene.Annotations[i].Occlude) continue;
            var anchor = _testedAnchor[i];
            _occluded[i] = scene.IsOccluded(eye, anchor, Vector3.Distance(eye, anchor) * OcclusionMargin, _boundsOf);
            (_tested[i], _testedEye[i]) = (true, eye);
            _placements[i] = _placements[i] with { Visibility = _occluded[i] ? AnnotationVisibility.Occluded : AnnotationVisibility.Visible };
            _cursor = i + 1;
            budget--;
        }
    }

    private void Occlude(int i) => _placements[i] = _placements[i] with { Visibility = AnnotationVisibility.Occluded };

    // Moves below a millionth of the distance from the origin do not count (float noise of recomposed matrices).
    private static bool Settled(Vector3 now, Vector3 then) =>
        Vector3.DistanceSquared(now, then) <= 1e-12f * Math.Max(1, Math.Max(now.LengthSquared(), then.LengthSquared()));

    private void Grow(int count)
    {
        if (_placements.Length >= count) return;
        var size = Math.Max(count, _placements.Length * 2);
        Array.Resize(ref _placements, size);
        Array.Resize(ref _occluded, size);
        Array.Resize(ref _tested, size);
        Array.Resize(ref _testedEye, size);
        Array.Resize(ref _testedAnchor, size);
    }

    private BoundingBox Bounds(MeshPrimitive primitive)
    {
        if (!_bounds.TryGetValue(primitive, out var box)) _bounds[primitive] = box = BoundingBox.FromPoints(primitive.Positions);
        return box;
    }
}

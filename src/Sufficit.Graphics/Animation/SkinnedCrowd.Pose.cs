using System.Numerics;
using System.Runtime.CompilerServices;

namespace Sufficit.Graphics.Animation;

public sealed partial class SkinnedCrowd
{
    /// <summary>Evaluates the pose of character <paramref name="character"/> into its palette now, whatever the level of detail.</summary>
    public void Evaluate(int character)
    {
        Pose(_clip[character], _time[character], Poses.Palette(character));
        _stale[character] = false;
    }

    // Samples every joint at the time, composes the joints parents first into the mesh's space (_model) and, when a
    // palette is given, writes inverseBind * joint into it: the same matrices Skin.ComputeJointMatrices gives for joint nodes.
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Pose(int clipIndex, float time, Span<Matrix4x4> palette)
    {
        var clip = _clips[clipIndex];
        Span<float> value = stackalloc float[4];
        var model = _model;
        foreach (var j in _order)
        {
            var translation = _restTranslation[j];
            if (clip.Translation[j] is { } t) { t.Evaluate(time, value); translation = new Vector3(value[0], value[1], value[2]); }
            var rotation = _restRotation[j];
            if (clip.Rotation[j] is { } r) { r.Evaluate(time, value, quaternion: true); rotation = new Quaternion(value[0], value[1], value[2], value[3]); }
            var scale = _restScale[j];
            if (clip.Scale[j] is { } s) { s.Evaluate(time, value); scale = new Vector3(value[0], value[1], value[2]); }
            var local = Compose(translation, rotation, scale);
            var parent = _parent[j];
            model[j] = parent < 0 ? local * _rootBase[j] : local * model[parent];
            if (!palette.IsEmpty) palette[j] = _inverseBind[j] * model[j];
        }
    }

    // Scale, then rotation, then translation, as Node.LocalMatrix and the renderers compose a node.
    private static Matrix4x4 Compose(Vector3 t, Quaternion rotation, Vector3 s)
    {
        var r = Matrix4x4.CreateFromQuaternion(rotation);
        return new Matrix4x4(
            r.M11 * s.X, r.M12 * s.X, r.M13 * s.X, 0,
            r.M21 * s.Y, r.M22 * s.Y, r.M23 * s.Y, 0,
            r.M31 * s.Z, r.M32 * s.Z, r.M33 * s.Z, 0,
            t.X, t.Y, t.Z, 1);
    }

    // Left, right, bottom, top and near planes of the view-projection (row vectors: clip = v * M), for the in-view test.
    // The far plane is left out: a character beyond it is too far to matter, and any depth convention works.
    private void SetPlanes(Matrix4x4 m)
    {
        var (x, y, w) = (new Vector4(m.M11, m.M21, m.M31, m.M41), new Vector4(m.M12, m.M22, m.M32, m.M42), new Vector4(m.M14, m.M24, m.M34, m.M44));
        (_planes[0], _planes[1], _planes[2], _planes[3], _planes[4]) = (w + x, w - x, w + y, w - y, w);
        for (var i = 0; i < _planes.Length; i++)
        {
            var length = new Vector3(_planes[i].X, _planes[i].Y, _planes[i].Z).Length();
            if (length > 0) _planes[i] /= length;
        }
    }

    private bool InFrustum(Vector3 center, float radius)
    {
        foreach (var plane in _planes)
            if (plane.X * center.X + plane.Y * center.Y + plane.Z * center.Z + plane.W < -radius) return false;
        return true;
    }
}

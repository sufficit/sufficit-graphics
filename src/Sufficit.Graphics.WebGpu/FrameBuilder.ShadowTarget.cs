namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    /// <summary>
    /// One shadow array as the executor holds it: layers (0 when released), size in texels and the frames since a pass last
    /// drew into it. Mirrors the executor's allocation rules (<c>shadowTargets</c> and <c>tintTargets</c>) exactly.
    /// </summary>
    private sealed class ShadowTarget
    {
        internal int Layers { get; private set; }
        internal int Size { get; private set; }
        private int _idle;

        /// <summary>
        /// Fixed-capacity arrays (cascades, spot and point lights): allocated with <paramref name="capacity"/> layers when a
        /// pass uses them, kept while idle for <see cref="ShadowReleaseFrames"/>, released at once when the capacity is 0.
        /// </summary>
        internal void Keep(int capacity, int size, bool used)
        {
            if (capacity <= 0) { Release(); return; }
            if (used) _idle = 0;
            else if (Layers == 0 || ++_idle > ShadowReleaseFrames) { Release(); return; }
            (Layers, Size) = (capacity, size);
        }

        /// <summary>
        /// Growing arrays (tint layers): <paramref name="used"/> layers this frame (-1: turned off). The executor keeps a
        /// larger array and recreates it at the used count when it is too small or another size.
        /// </summary>
        internal void Grow(int used, int size)
        {
            if (used < 0) { Release(); return; }
            if (used == 0)
            {
                if (Layers > 0 && ++_idle > ShadowReleaseFrames) Release();
                return;
            }
            _idle = 0;
            if (Size != size || Layers < used) (Layers, Size) = (used, size);
        }

        private void Release() => (Layers, Size, _idle) = (0, 0, 0);
    }
}

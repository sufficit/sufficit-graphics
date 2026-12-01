namespace Sufficit.Graphics.WebGpu;

internal sealed partial class RenderScale
{
    /// <summary>
    /// The last frame times in a ring and their median (C26). The median replaces C23's exponential average, which took its
    /// first sample after a change at full weight: one stalled frame there (a reallocation, a pipeline compiled on first
    /// use) made a useful step down look useless. Allocation-free after construction.
    /// </summary>
    private sealed class FrameWindow(int size)
    {
        private readonly double[] _ring = new double[size], _sorted = new double[size];
        private int _count, _next;

        internal void Clear() => (_count, _next) = (0, 0);

        /// <summary>Adds a frame time and returns the median of the window.</summary>
        internal double Add(double ms)
        {
            _ring[_next] = ms;
            _next = (_next + 1) % _ring.Length;
            if (_count < _ring.Length) _count++;
            return Median(_count);
        }

        /// <summary>The median of the newest <paramref name="count"/> frame times (at most those in the window).</summary>
        internal double Median(int count)
        {
            count = Math.Min(count, _count);
            // Insertion sort of at most Settle values: cheap, exact and allocation-free.
            for (var i = 0; i < count; i++)
            {
                var value = _ring[(_next - 1 - i + _ring.Length) % _ring.Length];
                var j = i - 1;
                for (; j >= 0 && _sorted[j] > value; j--) _sorted[j + 1] = _sorted[j];
                _sorted[j + 1] = value;
            }
            var half = count / 2;
            return count % 2 == 1 ? _sorted[half] : (_sorted[half - 1] + _sorted[half]) / 2;
        }
    }
}

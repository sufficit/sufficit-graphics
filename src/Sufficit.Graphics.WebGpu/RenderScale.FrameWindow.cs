namespace Sufficit.Graphics.WebGpu;

internal sealed partial class RenderScale
{
    /// <summary>
    /// The last frame times in a ring and their trimmed mean (C26): the mean without the fastest and slowest tenth. It
    /// replaces C23's exponential average, which took its first sample after a change at full weight, so one stalled frame
    /// there (a reallocation, a pipeline compiled on first use) made a useful step down look useless. Not a median: a
    /// GPU-bound browser presents at whole display intervals (a 25 ms frame alternates 16.7 and 33.3 ms), whose median can
    /// be the short interval and predicted a step up into frames over the target on the phone. Allocation-free after
    /// construction.
    /// </summary>
    private sealed class FrameWindow(int size)
    {
        private readonly double[] _ring = new double[size], _sorted = new double[size];
        private int _count, _next;

        internal int Count => _count;

        internal void Clear() => (_count, _next) = (0, 0);

        /// <summary>Adds a frame time.</summary>
        internal void Add(double ms)
        {
            _ring[_next] = ms;
            _next = (_next + 1) % _ring.Length;
            if (_count < _ring.Length) _count++;
        }

        /// <summary>
        /// The mean of the newest <paramref name="count"/> frame times (at most those in the window) without the fastest and
        /// slowest tenth of them.
        /// </summary>
        internal double Mean(int count)
        {
            count = Sort(count);
            var trim = count / 10;
            var sum = 0.0;
            for (var i = trim; i < count - trim; i++) sum += _sorted[i];
            return sum / (count - 2 * trim);
        }

        /// <summary>The median of the newest <paramref name="count"/> frame times (at most those in the window).</summary>
        internal double Median(int count) => _sorted[Sort(count) / 2];

        // Sorts the newest frame times into _sorted and returns how many there are.
        private int Sort(int count)
        {
            count = Math.Min(count, _count);
            // Insertion sort of at most UpSettle values: cheap, exact and allocation-free.
            for (var i = 0; i < count; i++)
            {
                var value = _ring[(_next - 1 - i + _ring.Length) % _ring.Length];
                var j = i - 1;
                for (; j >= 0 && _sorted[j] > value; j--) _sorted[j + 1] = _sorted[j];
                _sorted[j + 1] = value;
            }
            return count;
        }

        /// <summary>The mean of the newest <paramref name="count"/> frame times, each counted up to <paramref name="cap"/>.</summary>
        internal double Capped(int count, double cap)
        {
            count = Math.Min(count, _count);
            var sum = 0.0;
            for (var i = 0; i < count; i++) sum += Math.Min(cap, _ring[(_next - 1 - i + _ring.Length) % _ring.Length]);
            return sum / count;
        }
    }
}

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    /// <summary>
    /// Persistent object slots mirrored on the GPU. Each (node, primitive) or water surface keeps its slot for the
    /// builder's lifetime; only entries whose content changed are sent, as contiguous runs.
    /// </summary>
    private sealed class SlotStore
    {
        private readonly Dictionary<object, int> _ids = [];
        private float[] _data = new float[ObjectWords * 64];
        private bool[] _dirty = new bool[64];

        internal int Count { get; private set; }

        /// <summary>GPU buffer size in slots: a power of two, so growth is rare and both sides agree on it.</summary>
        internal int Capacity { get; private set; } = 64;

        /// <summary>True when the capacity grew since the last <see cref="TakeDirtyRuns"/> (the GPU buffer is recreated).</summary>
        internal bool Grew { get; private set; }

        internal int Slot(object key)
        {
            if (_ids.TryGetValue(key, out var slot)) return slot;
            slot = Count++;
            _ids[key] = slot;
            if (Count > Capacity)
            {
                Capacity *= 2;
                Array.Resize(ref _data, Capacity * ObjectWords);
                Array.Resize(ref _dirty, Capacity);
                Grew = true;
            }
            _dirty[slot] = true;
            return slot;
        }

        /// <summary>Stores an entry, marking the slot dirty only when its content changed.</summary>
        internal void Set(int slot, ReadOnlySpan<float> entry)
        {
            var target = _data.AsSpan(slot * ObjectWords, ObjectWords);
            if (!_dirty[slot] && target.SequenceEqual(entry)) return;
            entry.CopyTo(target);
            _dirty[slot] = true;
        }

        internal void MarkAll() => Array.Fill(_dirty, true, 0, Count);

        /// <summary>Dirty slots as (start, count) runs, clearing the flags.</summary>
        internal List<(int Start, int Count)> TakeDirtyRuns()
        {
            if (Grew) MarkAll();
            Grew = false;
            var runs = new List<(int, int)>();
            for (var i = 0; i < Count;)
            {
                if (!_dirty[i]) { i++; continue; }
                var start = i;
                while (i < Count && _dirty[i]) _dirty[i++] = false;
                runs.Add((start, i - start));
            }
            return runs;
        }

        internal ReadOnlySpan<float> Entries(int start, int count) => _data.AsSpan(start * ObjectWords, count * ObjectWords);
    }
}

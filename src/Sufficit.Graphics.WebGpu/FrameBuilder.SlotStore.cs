namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    /// <summary>
    /// Persistent object slots mirrored on the GPU. Each (node, primitive, instance) or water surface keeps its slot for the
    /// builder's lifetime; only entries whose content changed are sent, as contiguous runs.
    /// </summary>
    private sealed class SlotStore
    {
        private readonly Dictionary<SlotKey, int> _ids = [];
        private readonly Stack<int> _free = new();
        private int[] _stamp = new int[64];
        private int _frame = 1;
        private readonly List<(int Start, int Count)> _runs = [];
        private float[] _data = new float[ObjectWords * 64];
        private bool[] _dirty = new bool[64];

        internal int Count { get; private set; }

        /// <summary>GPU buffer size in slots: a power of two, so growth is rare and both sides agree on it.</summary>
        internal int Capacity { get; private set; } = 64;

        /// <summary>True when the capacity grew since the last <see cref="TakeDirtyRuns"/> (the GPU buffer is recreated).</summary>
        internal bool Grew { get; private set; }

        /// <summary>
        /// Slot of an owner (a node or a water surface) and, for nodes, one of its primitives and the instance (-1 for a
        /// node without <see cref="Node.Instances"/>).
        /// </summary>
        internal int Slot(object owner, object? part = null, int instance = -1)
        {
            var key = new SlotKey(owner, part, instance);
            if (_ids.TryGetValue(key, out var slot))
            {
                _stamp[slot] = _frame;
                return slot;
            }
            slot = _free.Count > 0 ? _free.Pop() : Count++;
            _ids[key] = slot;
            if (Count > Capacity)
            {
                Capacity *= 2;
                Array.Resize(ref _data, Capacity * ObjectWords);
                Array.Resize(ref _dirty, Capacity);
                Array.Resize(ref _stamp, Capacity);
                Grew = true;
            }
            _dirty[slot] = true;
            _stamp[slot] = _frame;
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

        /// <summary>Ends the frame: slots asked for from now on belong to the next one.</summary>
        internal void NextFrame() => _frame++;

        /// <summary>Frees the slots nobody asked for in the current frame, so later keys reuse them.</summary>
        internal void Sweep()
        {
            List<SlotKey>? gone = null;
            foreach (var (key, slot) in _ids)
                if (_stamp[slot] != _frame) (gone ??= []).Add(key);
            if (gone is null) return;
            foreach (var key in gone)
            {
                _free.Push(_ids[key]);
                _ids.Remove(key);
            }
        }

        internal void MarkAll() => Array.Fill(_dirty, true, 0, Count);

        /// <summary>Dirty slots as (start, count) runs, clearing the flags. The list is reused by the next call.</summary>
        internal List<(int Start, int Count)> TakeDirtyRuns()
        {
            if (Grew) MarkAll();
            Grew = false;
            var runs = _runs;
            runs.Clear();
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

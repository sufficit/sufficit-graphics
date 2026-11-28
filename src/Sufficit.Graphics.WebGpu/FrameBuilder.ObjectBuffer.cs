namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    /// <summary>Growable float storage for object entries, reused between frames to avoid per-float list appends.</summary>
    private sealed class ObjectBuffer(float[] storage)
    {
        internal float[] Storage { get; private set; } = storage;
        internal int Count { get; private set; }

        internal Span<float> Append()
        {
            if (Count + ObjectWords > Storage.Length)
            {
                var grown = new float[Math.Max(Storage.Length * 2, Count + ObjectWords)];
                Array.Copy(Storage, grown, Count);
                Storage = grown;
            }
            var span = Storage.AsSpan(Count, ObjectWords);
            span.Clear();
            Count += ObjectWords;
            return span;
        }

    }
}

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static Sufficit.Graphics.WebGpu.PacketWords;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class GpuInstanceSets
{
    private readonly List<uint> _entries = [], _args = [];
    // Record upload runs of this frame: first record, count (as float bits), then the records.
    private readonly List<float> _uploads = [];
    private Vector3 _eye = new(float.NaN);
    private bool _windy;

    /// <summary>Set entries this frame (header word 46).</summary>
    internal int SetCount => _entries.Count / SetWords;

    /// <summary>Indirect argument records this frame (header word 48).</summary>
    internal int ArgRecords => _args.Count / ArgsWords;

    /// <summary>Record upload runs this frame (header word 51).</summary>
    internal int UploadRuns { get; private set; }

    /// <summary>Entries the instance buffer needs: the CPU-built list, then the culling pass's regions (header word 49).</summary>
    internal int InstanceCapacity { get; private set; }

    /// <summary>Words of the sections this frame: set entries, argument records, record uploads.</summary>
    internal int Words => _entries.Count + _args.Count + _uploads.Count;

    /// <summary>
    /// What a shadow layer drawn with the GPU lists could show changed: records were uploaded, the camera moved (the lists
    /// depend on it) or the wind sways them. Layers holding GPU-culled casters are drawn again (<see cref="ShadowCache"/>).
    /// </summary>
    internal bool CastersChanged { get; private set; }

    /// <summary>
    /// Starts a frame: the records to upload (moved nodes and instances start again; at most <see cref="RecordsPerFrame"/>),
    /// the object entry of each set (wind words; the model comes from the records), the numbering of the argument records.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal void Prepare(FrameScene scene, ObjectSlots slots, Vector3 eye, bool full, float windSpeed)
    {
        _uploads.Clear();
        UploadRuns = 0;
        if (_sets.Count == 0) { CastersChanged = false; return; }
        if (full) Reupload();
        var (budget, uploaded) = (RecordsPerFrame, false);
        foreach (var records in _records)
        {
            var instances = records.Node.Instances!;
            var world = scene.WorldArray[records.NodeIndex];
            if (records.Version != instances.Version || records.VisibilityVersion != instances.VisibilityVersion || !records.World.Equals(world))
            {
                // Start again; what was uploaded keeps drawing until it is replaced.
                (records.Version, records.VisibilityVersion, records.World, records.Cursor) = (instances.Version, instances.VisibilityVersion, world, 0);
            }
            if (records.Cursor >= instances.Count || budget <= 0) continue;
            var count = Math.Min(budget, instances.Count - records.Cursor);
            Upload(records, instances, records.Cursor, count, world);
            records.Cursor += count;
            records.Uploaded = Math.Max(records.Uploaded, records.Cursor);
            (budget, uploaded) = (budget - count, true);
        }
        Span<float> entry = stackalloc float[FrameBuilder.ObjectWords];
        var (windy, sways) = (windSpeed > 0 || _windy, false);
        _windy = windSpeed > 0;
        var number = 0;
        foreach (var set in _sets)
        {
            // Only the wind words matter (the vertex shader builds the model and normal from the record); bend, then the
            // per-instance base and height filled in by the shader, then this primitive's flutter.
            entry.Clear();
            PacketWords.Write(entry[..16], Matrix4x4.Identity);
            PacketWords.Write(entry.Slice(16, 16), Matrix4x4.Identity);
            (entry[40], entry[41], entry[42], entry[43]) = (set.Response, 0, 1, set.Flutter);
            slots.Set(set.Slot, entry);
            sways |= set.Response > 0 || set.Flutter > 0;
            set.MainArgs = number++;
            set.ShadowArgs = set.Casts ? number++ : -1;
        }
        CastersChanged = uploaded || full || eye != _eye || (windy && sways);
        _eye = eye;
    }

    /// <summary>Appends the main draw of every set (one indirect draw each) to the opaque draws.</summary>
    internal void AddMainDraws(List<uint> draws)
    {
        foreach (var set in _sets) AddDraw(draws, (uint)set.Pipeline, (uint)set.Mesh, (uint)set.Material, (uint)set.MainArgs, Indirect);
    }

    /// <summary>Appends the shadow-list draw of every casting set to a shadow pass; returns the draws added.</summary>
    internal uint AddShadowDraws(List<uint> shadowDraws)
    {
        var added = 0u;
        foreach (var set in _sets)
        {
            if (set.ShadowArgs < 0) continue;
            AddDraw(shadowDraws, set.ShadowKey >= 0 ? 1u : 0u, (uint)set.Mesh, (uint)Math.Max(0, set.ShadowKey), (uint)set.ShadowArgs, Indirect);
            added++;
        }
        return added;
    }

    /// <summary>
    /// Ends the frame once the CPU-built instance list is complete (<paramref name="cpuInstances"/> entries): each list gets
    /// its region after it, as large as the set, and the set entries and argument records are written.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal void Finish(int cpuInstances, float shadowDistance, float animatedDistance = 0)
    {
        _entries.Clear();
        _args.Clear();
        var start = cpuInstances;
        for (var index = 0; index < _sets.Count; index++)
        {
            var set = _sets[index];
            var instances = set.Records.Node.Instances!;
            var count = Math.Clamp(set.Records.Uploaded - set.First, 0, set.Count);
            var main = start;
            start += count;
            var shadow = set.ShadowArgs >= 0 ? start : 0;
            if (set.ShadowArgs >= 0) start += count;
            var (center, radius) = (set.Local.Center, set.Local.Size.Length() * .5f);
            var (low, high) = (set.Plant.Min, set.Plant.Max);
            _entries.Add((uint)(set.Records.Offset + set.First)); _entries.Add((uint)count); _entries.Add((uint)set.Slot);
            _entries.Add(set.ShadowArgs >= 0 ? 3u : 1u);
            _entries.Add((uint)main); _entries.Add((uint)set.MainArgs); _entries.Add((uint)shadow); _entries.Add((uint)Math.Max(0, set.ShadowArgs));
            Floats(center.X, center.Y, center.Z, radius);
            // The shadow list's reach: the lighting's shadow distance, the node's own (NodeInstances.ShadowDistance) and,
            // while the wind sways the set, the quality's limit for animated casters (C32).
            var reach = shadowDistance;
            if (instances.ShadowDistance > 0) reach = Math.Min(reach, instances.ShadowDistance);
            if (animatedDistance > 0 && _windy && (set.Response > 0 || set.Flutter > 0)) reach = Math.Min(reach, animatedDistance);
            Floats(instances.DrawDistance, instances.FadeDistance, reach, 0);
            Floats(low.X, low.Y, low.Z, 0);
            Floats(high.X, high.Y, high.Z, 0);
            _entries.Add((uint)index);
            for (var pad = 25; pad < SetWords; pad++) _entries.Add(0);
            Args(set.IndexCount, main);
            if (set.ShadowArgs >= 0) Args(set.IndexCount, shadow);
        }
        InstanceCapacity = start;
    }

    /// <summary>Writes the set entries, the argument records and the record uploads; returns the new offset.</summary>
    internal int Write(Span<float> words, int offset)
    {
        offset = Copy(_entries, words, offset);
        offset = Copy(_args, words, offset);
        CollectionsMarshal.AsSpan(_uploads).CopyTo(words[offset..]);
        return offset + _uploads.Count;
    }

    private void Floats(float x, float y, float z, float w)
    {
        _entries.Add(BitConverter.SingleToUInt32Bits(x)); _entries.Add(BitConverter.SingleToUInt32Bits(y));
        _entries.Add(BitConverter.SingleToUInt32Bits(z)); _entries.Add(BitConverter.SingleToUInt32Bits(w));
    }

    private void Args(uint indexCount, int firstInstance)
    {
        _args.Add(indexCount); _args.Add(0); _args.Add(0); _args.Add(0); _args.Add((uint)firstInstance);
    }

    // One run of records: the instance's world matrix (instance, then node) as its first three columns with the
    // translation in w; hidden instances are zero (the culling pass skips a zero scale).
    private void Upload(CulledRecords records, NodeInstances instances, int first, int count, Matrix4x4 world)
    {
        _uploads.Add(BitConverter.UInt32BitsToSingle((uint)(records.Offset + first)));
        _uploads.Add(BitConverter.UInt32BitsToSingle((uint)count));
        for (var i = first; i < first + count; i++)
        {
            if (!instances.IsVisible(i)) { for (var w = 0; w < RecordWords; w++) _uploads.Add(0); continue; }
            var instance = instances.Matrix(i);
            var m = instance * world;
            _uploads.Add(m.M11); _uploads.Add(m.M12); _uploads.Add(m.M13); _uploads.Add(m.M41);
            _uploads.Add(m.M21); _uploads.Add(m.M22); _uploads.Add(m.M23); _uploads.Add(m.M42);
            _uploads.Add(m.M31); _uploads.Add(m.M32); _uploads.Add(m.M33); _uploads.Add(m.M43);
        }
        UploadRuns++;
    }
}

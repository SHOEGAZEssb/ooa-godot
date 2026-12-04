namespace Oracle.Core;

/// <summary>Appraised ring types and lifetime appraisal count, separate from the pending pouch.</summary>
public sealed class RingCollection
{
    private ulong _obtained;
    public byte AppraisalCount { get; private set; }
    internal bool Any => _obtained != 0;

    /// <summary>Whether this ring type has been added to the collection.</summary>
    public bool Contains(byte ring) => ring < UnappraisedRings.Capacity && (_obtained & (1UL << ring)) != 0;

    internal void CountAppraisal()
    {
        if (AppraisalCount < byte.MaxValue)
            AppraisalCount++;
    }

    /// <summary>Add a known ring type, returning false if it was already collected.</summary>
    internal bool Add(byte ring)
    {
        if (ring >= UnappraisedRings.Capacity)
            throw new ArgumentOutOfRangeException(nameof(ring));
        var added = !Contains(ring);
        _obtained |= 1UL << ring;
        return added;
    }

    internal RingCollectionProgress Snapshot() => new(_obtained, AppraisalCount);

    internal void Restore(RingCollectionProgress progress) =>
        (_obtained, AppraisalCount) = (progress.Obtained, progress.AppraisalCount);
}

internal readonly record struct RingCollectionProgress(ulong Obtained, byte AppraisalCount);

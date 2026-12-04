namespace Oracle.Core;

/// <summary>Appraised rings carried in the original one-, three-, or five-slot box.</summary>
public sealed class RingBox
{
    private readonly byte[] _slots = [0xff, 0xff, 0xff, 0xff, 0xff];

    public byte Level { get; private set; }
    public int Capacity => Level == 0 ? 0 : Level * 2 - 1;
    public ReadOnlySpan<byte> Slots => _slots.AsSpan(0, Capacity);

    internal void Grant() => Level = Math.Max((byte)1, Level);

    internal void Put(int index, byte ring)
    {
        if ((uint)index >= Capacity || (ring >= 64 && ring != 0xff))
            throw new ArgumentOutOfRangeException(nameof(index));
        if (ring != 0xff && Array.IndexOf(_slots, ring) is int prior && prior >= 0)
            _slots[prior] = 0xff;
        _slots[index] = ring;
    }

    internal RingBoxProgress Snapshot()
    {
        ulong packed = 0;
        for (var index = 0; index < Capacity; index++)
            if (_slots[index] != 0xff)
                packed |= (ulong)(_slots[index] + 1) << (index * 8);
        return new(Level, packed);
    }

    internal void Restore(RingBoxProgress state, RingCollection collection)
    {
        if (state.Level > 3)
            throw new InvalidDataException("Invalid ring box level.");
        Level = state.Level;
        if ((state.Packed >> (Capacity * 8)) != 0)
            throw new InvalidDataException("Saved rings exceed the ring box capacity.");
        Array.Fill(_slots, (byte)0xff);
        for (var index = 0; index < Capacity; index++)
        {
            var code = (byte)(state.Packed >> (index * 8));
            if (code == 0)
                continue;
            var ring = (byte)(code - 1);
            if (!collection.Contains(ring) || Array.IndexOf(_slots, ring) >= 0)
                throw new InvalidDataException("Invalid saved contents in ring box.");
            _slots[index] = ring;
        }
    }
}

internal readonly record struct RingBoxProgress(byte Level, ulong Packed);

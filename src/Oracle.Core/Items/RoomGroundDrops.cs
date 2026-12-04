namespace Oracle.Core;

internal readonly record struct EnemyLootSource(byte Enemy, WalkingPosition Position, EnemyDefeatPuff Puff, short Z = 0);

/// <summary>Room-local slots for the ordinary item parts supported by the ground engine.</summary>
internal sealed class RoomGroundDrops
{
    private const int SlotCount = 16;
    private readonly GroundItemDrop?[] _slots = new GroundItemDrop?[SlotCount];
    private readonly object?[] _linkedParts = new object?[SlotCount];
    private readonly EnemyLootSource?[] _smoke = new EnemyLootSource?[SlotCount];

    internal IEnumerable<GroundItemDrop> Active => _slots.OfType<GroundItemDrop>();

    internal bool TryAllocate(TileProducedDrop source)
    {
        if (!GroundItemDrop.Supports(source.Kind))
            return false;
        var slot = FindFreeSlot();
        if (slot < 0)
            return false;
        _slots[slot] = new(source.Kind, source.Position, (byte)slot);
        return true;
    }

    internal void ReserveLinkedPart(object owner)
    {
        if (Array.IndexOf(_linkedParts, owner) < 0 && FindFreeSlot() is >= 0 and var slot)
            _linkedParts[slot] = owner;
    }

    internal void ReleaseLinkedPart(object owner)
    {
        if (Array.IndexOf(_linkedParts, owner) is >= 0 and var slot)
            _linkedParts[slot] = null;
    }

    internal void AddSmoke(EnemyLootSource source)
    {
        if (FindFreeSlot() is not (>= 0 and var slot))
            return;
        // Native objectCopyPosition copies the pixel coordinates, leaving position subpixels clear.
        var position = new WalkingPosition((ushort)(source.Position.X & 0xff00), (ushort)(source.Position.Y & 0xff00));
        _smoke[slot] = source with { Position = position, Z = (short)(source.Z & 0xff00) };
        source.Puff.OwnsDropPart = true;
    }

    internal void Tick(int frame, WalkingPosition link, LinkVitality vitality, RupeeWallet wallet,
        Func<EnemyLootSource, byte?>? rollEnemyLoot = null)
    {
        for (var index = 0; index < _slots.Length; index++)
        {
            if (_smoke[index] is { } smoke)
            {
                if (smoke.Puff.FinishedThisUpdate)
                {
                    _smoke[index] = null;
                    if (rollEnemyLoot?.Invoke(smoke) is { } kind)
                        _slots[index] = new(kind, smoke.Position, (byte)index, smoke.Z);
                }
                // A replacement part starts initialization on the following update.
                continue;
            }

            if (_slots[index] is not { } drop)
                continue;
            if (drop.Tick(frame, link))
                switch (drop.Kind)
                {
                    case GroundItemDrop.Heart: vitality.Heal(GroundItemDrop.HeartRefill); break;
                    case GroundItemDrop.OneRupee: wallet.Credit(1); break;
                    case GroundItemDrop.FiveRupees: wallet.Credit(5); break;
                }
            if (drop.Removed)
                _slots[index] = null;
        }
    }

    internal void Reset()
    {
        Array.Clear(_slots);
        Array.Clear(_linkedParts);
        Array.Clear(_smoke);
    }

    private int FindFreeSlot()
    {
        for (var index = 0; index < SlotCount; index++)
            if (_slots[index] is null && _linkedParts[index] is null && _smoke[index] is null)
                return index;
        return -1;
    }
}

namespace Oracle.Core;

/// <summary>Room-local slots for the ordinary item parts supported by the ground engine.</summary>
internal sealed class RoomGroundDrops
{
    private readonly GroundItemDrop?[] _slots = new GroundItemDrop?[16];

    internal IEnumerable<GroundItemDrop> Active => _slots.OfType<GroundItemDrop>();

    internal bool TryAllocate(TileProducedDrop source)
    {
        if (!GroundItemDrop.Supports(source.Kind))
            return false;
        var slot = Array.IndexOf(_slots, null);
        if (slot < 0)
            return false;
        _slots[slot] = new(source.Kind, source.Position, (byte)slot);
        return true;
    }

    internal void Tick(int frame, WalkingPosition link, LinkVitality vitality, RupeeWallet wallet)
    {
        for (var index = 0; index < _slots.Length; index++)
        {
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

    internal void Reset() => Array.Clear(_slots);
}

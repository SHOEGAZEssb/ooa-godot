namespace Oracle.Core;

/// <summary>Room-visit item parts, allocation, and native loot rules shared by route and generic room controllers.</summary>
internal sealed class RoomLootSession
{
    private readonly RoomGroundDrops _parts = new();
    private ItemDropRules? _rules;
    private OracleRandom? _rng;
    private int _allowedKinds;

    internal IEnumerable<GroundItemDrop> Active => _parts.Active;
    internal RoomPartSlots PartSlots => _parts.PartSlots;
    internal bool Enabled => _allowedKinds != 0;
    internal bool HasRules => _rules is not null;
    internal void BindParts(RoomEnemyActors? enemies) => enemies?.BindPartSlots(_parts.PartSlots);

    internal void Enable(byte kind)
    {
        if (!GroundItemDrop.Supports(kind))
            throw new ArgumentOutOfRangeException(nameof(kind));
        _allowedKinds |= 1 << kind;
    }

    internal void Configure(ItemDropRules rules, OracleRandom random) => (_rules, _rng) = (rules, random);
    internal void Reset() => _parts.Reset();

    internal bool Allocate(TileProducedDrop drop, RoomTileState tiles, RoomTerrain? terrain)
        => CanShow(drop.Kind, drop.Position, tiles, terrain) && _parts.TryAllocate(drop);

    internal void RollTerrain(byte selector, WalkingPosition position, RoomTileState tiles, RoomTerrain? terrain)
    {
        if (_rules?.RollTerrain(selector, _rng!, IsEligible) is { } kind)
            Allocate(new(kind, position), tiles, terrain);
    }

    internal void TickAfterActors(int frame, WalkingPosition link, LinkVitality vitality, RupeeWallet wallet,
        RoomEnemyActors? enemies, RoomTileState tiles, RoomTerrain? terrain, bool rollEnemyLoot, Action<int>? heartRefill = null)
    {
        if (rollEnemyLoot && _rules is not null && enemies is not null)
        {
            // Linked parts are present while their owners recoil, until the smoke owns a slot.
            foreach (var darknut in enemies.Darknuts)
                if (darknut.State != 0 && !darknut.Removed)
                    _parts.ReserveLinkedPart(darknut);
            foreach (var effect in enemies.LootSources())
                _parts.AddSmoke(effect);
            foreach (var darknut in enemies.Darknuts)
                if (darknut.Removed)
                    _parts.ReleaseLinkedPart(darknut);
        }

        // Enemy and smoke allocations are complete before any part can free its slot.
        enemies?.TickProjectiles(tiles.Collisions);
        _parts.Tick(frame, link, vitality, wallet, rollEnemyLoot ? RollEnemy : null, heartRefill);
        return;

        byte? RollEnemy(EnemyLootSource source)
        {
            var result = _rules?.RollEnemy(source.Enemy, _rng!, IsEligible);
            return result is { } kind && CanShow(kind, source.Position, tiles, terrain) ? kind : null;
        }
    }

    private bool CanShow(byte kind, WalkingPosition position, RoomTileState tiles, RoomTerrain? terrain)
    {
        var cell = ((position.Y >> 8) & 0xf0) | (position.X >> 12);
        return (1 << kind & _allowedKinds) != 0 && (uint)cell < tiles.Collisions.Length &&
            tiles.Collisions[cell] == 0 && terrain?.Types[cell] == 0;
    }

    private static bool IsEligible(byte kind) => kind is <= 3 or 0x0f;
}

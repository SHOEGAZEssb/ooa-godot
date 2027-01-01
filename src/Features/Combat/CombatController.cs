
namespace Oracles;

/// <summary>Routes Link's attacks to live object and terrain handlers in the current room.</summary>
public sealed class CombatController
{
    private string AssetRoot => _rooms.AssetRoot;

    private readonly RoomSession _rooms;
    private readonly RoomView _roomView;
    private readonly RoomEntityManager _entities;
    private readonly BreakableTileDatabase _breakables;
    private readonly OracleSaveData _saveData;
    private readonly OracleSoundEngine _sound;
    private readonly Func<long> _animationTick;
    private readonly LinkItemDatabase _linkItems;
    private ICombatEffectObserver? _effectObserver;
    internal bool UsesOwners(RoomSession rooms, RoomEntityManager entities) =>
        ReferenceEquals(_rooms,rooms) && ReferenceEquals(_entities,entities);

    public CombatController(
        RoomSession rooms,
        RoomView roomView,
        RoomEntityManager entities,
        BreakableTileDatabase breakables,
        OracleSaveData saveData,
        OracleSoundEngine sound,
        Func<long> animationTick)
    {
        if (!ReferenceEquals(rooms.SaveData,saveData) || rooms.AssetRoot != entities.AssetRoot ||
            rooms.AssetRoot != breakables.AssetRoot || !ReferenceEquals(rooms.RuntimeState,entities.RuntimeState))
            throw new ArgumentException("Combat requires the room's selected pack, live save and runtime owners.");
        _rooms = rooms;
        _roomView = roomView;
        _entities = entities;
        _breakables = breakables;
        _saveData = saveData;
        _sound = sound;
        _animationTick = animationTick;
        _linkItems = LinkItemDatabase.For(AssetRoot);
    }

    public bool ApplySwordHit(Player player, Rect2 hitbox)
    {
        return _entities.ApplySwordHit(
            hitbox,
            player.Position,
            player.SwordDamage,
            player.SwordKnockbackStrength,
            collectItemDrops: true,
            attackerKnockback: response =>
                player.QueueSwordCollisionKnockback(
                    response.SourcePosition,
                    response.Frames),
            swordState: player.SwordCollisionState,
            swordLevel: player.Inventory.SwordLevel,
            itemZ: player.MeleeItemZ,
            deferredContact: player.QueueSwordEnemyContact,
            meleeActive: () => player.IsAttacking || player.NativePunchChildActive,
            ridingSwordOwner: player.IsAttacking && (player.MinecartRideActive || player.RaftRideActive) ? player : null,
            itemCollisionType: player.NativePunchChildActive
                ? player.NativePunchChildExpert ? ItemCollisionType.ExpertPunch : ItemCollisionType.FistPunch
                : null);
    }

    public bool ApplySwordTileHit(Player player, int direction, bool swordPoke)
    {
        int source = player.Inventory.SwordLevel <= 1
            ? BreakableTileDatabase.SourceSwordLevel1
            : BreakableTileDatabase.SourceSwordLevel2;
        return ApplyTileHit(player, direction, source, swordPoke);
    }

    public bool ApplyExpertsRingTileHit(Player player, int direction) =>
        ApplyTileHit(
            player, direction, BreakableTileDatabase.SourceExpertsRing,
            swordPoke: true);

    internal bool ApplyBiggoronTileHit(Player player,int sector)
    {
        // Biggoron always selects L2, regardless of the ordinary sword level.
        return ApplyTileHit(player,sector,BreakableTileDatabase.SourceSwordLevel2,
            swordPoke:false);
    }

    public bool ApplyLandedTileHit(Vector2 linkPosition)
        => ApplyItemTileHit(linkPosition + new Vector2(0, 5), BreakableTileDatabase.SourceLanded);

    internal bool ApplyItemTileHit(Vector2 point, int source)
    {
        OracleRoomData room = _rooms.CurrentRoom;
        if (_breakables.TryBreak(
                room,
                source,
                point,
                _saveData,
                _rooms.ActiveGroup,
                _animationTick,
                LinkedRoomNeighbor,
                out BreakableTileBreak result) !=
            BreakableTileBreakStatus.Broken)
        {
            return false;
        }

        result.ApplyCommonEffects(
            _sound.PlaySound, _entities.SpawnBreakableDrop);
        SpawnBreakEffect(result.TileCenter, result.Record.Effect);
        _roomView.QueueRedraw();
        return true;
    }

    private bool ApplyTileHit(
        Player player, int direction, int breakableSource, bool swordPoke)
    {
        // commonCode2.s: tryBreakTileWithSword leaves the previous probe intact above the height limit.
        const byte minimumDecrementedZ = 0xf6;
        if (unchecked((byte)(player.EnemyContactZ - 1)) < minimumDecrementedZ) return false;
        OracleRoomData room = _rooms.CurrentRoom;
        Vector2 sample = player.Position + _linkItems.SwordTileOffset(direction);
        Vector2 point = new(unchecked((byte)Mathf.FloorToInt(sample.X)), unchecked((byte)Mathf.FloorToInt(sample.Y)));
        byte position = (byte)room.GetPackedPosition(point);
        byte originalTile = room.ReadNativeLayoutByte(position, _rooms.RuntimeState);
        BreakableTileBreakStatus breakStatus = _breakables.TryBreak(
            room,
            breakableSource,
            point,
            _saveData,
            _rooms.ActiveGroup,
            _animationTick,
            LinkedRoomNeighbor,
            out BreakableTileBreak result);
        // hFF93/hFF92 describe the original tile even when the break failed or replaced it.
        _rooms.RuntimeState.SetField("wccb0", position);
        _rooms.RuntimeState.SetField("wccaf", originalTile);
        if (breakStatus == BreakableTileBreakStatus.Broken)
        {
            result.ApplyCommonEffects(
                _sound.PlaySound, _entities.SpawnBreakableDrop);
            SpawnBreakEffect(result.TileCenter, result.Record.Effect);
            _roomView.QueueRedraw();
            return true;
        }
        if (breakStatus == BreakableTileBreakStatus.Unchanged)
            return false;

        byte tile = room.GetMetatile(point);
        int collisionSet = Math.Clamp(room.ActiveCollisions, 0, 5);
        if (_linkItems.IsBombableClinkTile(collisionSet, tile))
        {
            _sound.PlaySound(SoundId.SndClink2);
            SpawnClinkEffect(point, flickers: false);
            return true;
        }
        if (!swordPoke ||
            _linkItems.IsSilentClinkTile(collisionSet, tile) ||
            room.GetTerrainInfo(point).Collision != 0x0f)
        {
            return false;
        }

        SpawnClinkEffect(point, flickers: true);
        return true;
    }

    private int? LinkedRoomNeighbor(Vector2I direction) =>
        _rooms.TryGetNeighbor(direction, out int neighbor) ? neighbor : null;

    internal void SetEffectObserver(ICombatEffectObserver? observer) =>
        _effectObserver = observer;

    private void SpawnClinkEffect(Vector2 position, bool flickers)
    {
        // commonCode2.s @createClink returns on a full interaction pool.
        if (!_entities.InteractionSlotAvailable) return;
        var effect = _entities.Spawn<ClinkEffect>(new SwordWallClinkSpawn(position, flickers, PlaySound: flickers));
        _effectObserver?.OnClinkEffectSpawned(effect);
    }

    internal void SpawnBreakEffect(Vector2 point, int effect)
    {
        // tryToBreakTile_body retains terrain/drop effects on allocation failure.
        if (!_entities.InteractionSlotAvailable) return;
        if (BreakableTileEffectSpawn.Create(
                _rooms.CurrentRoom, point, effect) is { } spawn)
        {
            _entities.Spawn(spawn);
        }
    }
}

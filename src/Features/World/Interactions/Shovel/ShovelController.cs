
namespace Oracles;

/// <summary>
/// Resolves ITEM_SHOVEL ($15) against the imported breakable-tile table.
/// Link owns the parent-item timing; this controller performs the child
/// item's single state-0 tile attempt.
/// </summary>
public sealed class ShovelController
{
    private readonly RoomSession _rooms;
    private readonly BreakableTileDatabase _breakables;
    private readonly RoomView _roomView;
    private readonly RoomEntityManager _entities;
    private readonly OracleSaveData _saveData;
    private readonly Action<int> _playSound;
    private readonly Func<long> _animationTick;
    private ShovelItemRoomEntity? _child;
    internal int ChildCounter => _child is { Finished: false } child ? child.Counter : 0;
    internal bool ChildActive => _child is { Finished: false };
    internal Vector2 ChildPosition => _child?.Position ?? Vector2.Zero;
    internal Rect2 ChildHitbox => Hitbox(ChildPosition);

    private NativeItemAttributes Attributes => ObjectCollisionDatabase.For(_rooms.AssetRoot).ItemAttributes(ItemId.Shovel);

    private Rect2 Hitbox(Vector2 point)
    {
        var attributes = Attributes;
        var radius = new Vector2(attributes.RadiusX, attributes.RadiusY);
        return new Rect2(point - radius, radius * 2);
    }

    public ShovelController(
        RoomSession rooms,
        BreakableTileDatabase breakables,
        RoomView roomView,
        RoomEntityManager entities,
        OracleSaveData saveData,
        Action<int> playSound,
        Func<long> animationTick)
    {
        if (rooms.AssetRoot != entities.AssetRoot || rooms.AssetRoot != breakables.AssetRoot ||
            !ReferenceEquals(rooms.RuntimeState, entities.RuntimeState) || !ReferenceEquals(rooms.SaveData, saveData))
            throw new ArgumentException("Shovel input requires the selected room, entity and save owners.");
        if (entities.Shovel is not null)
            throw new InvalidOperationException("Shovel input requires one reserved-child owner.");
        _rooms = rooms;
        _breakables = breakables;
        _roomView = roomView;
        _entities = entities;
        _saveData = saveData;
        _playSound = playSound;
        _animationTick = animationTick;
        entities.Shovel = this;
    }

    internal bool TryCreateChild(NativeItemChildPose pose)
    {
        // itemCreateChildIfDoesntExistAlready admits only one physical shovel.
        // On refusal the parent clears; no tile attempt or sound is published.
        if (ChildActive) return false;
        _child = _entities.TryCreateNativeItem(() => new ShovelItemRoomEntity(
            _rooms.RuntimeState, Attributes,
            pose, this));
        return _child is not null;
    }

    internal void ClearChild()
    {
        if (_child is { } child)
        {
            child.ReleaseNativeItemSlot();
            _entities.RetireEntity(child);
            _child = null;
        }
    }

    public bool TryDig(Vector2 point, Vector2I direction)
    {
        _entities.ApplyShovelHit(Hitbox(point), point);

        OracleRoomData room = _rooms.CurrentRoom;
        byte tile = room.GetMetatile(point);
        if (!_breakables.TryGet(
                room.ActiveCollisions, tile,
                out BreakableTileRecord record) ||
            !record.AllowsSource(BreakableTileDatabase.SourceShovel))
        {
            _playSound(SoundId.SndClink);
            return false;
        }
        if ((record.Effect & 0x1f) is not (0x00 or 0x09 or 0x19 or 0x0a or 0x1f))
        {
            throw new InvalidOperationException(
                $"Unsupported shovel break effect ${record.Effect:x2} for " +
                $"collision set ${room.ActiveCollisions:x2}, tile ${tile:x2}.");
        }

        if (_breakables.TryBreak(
                room,
                BreakableTileDatabase.SourceShovel,
                point,
                _saveData,
                _rooms.ActiveGroup,
                _animationTick,
                linkedRoomNeighbor: null,
                out BreakableTileBreak result) !=
            BreakableTileBreakStatus.Broken)
        {
            _playSound(SoundId.SndClink);
            return false;
        }

        result.ApplyCommonEffects(
            _playSound,
            (drop, position) => _entities.SpawnBreakableDrop(drop, position, dugUp: true),
            _rooms.RuntimeState);

        if ((record.Effect & 0x1f) == 0x0a)
            _entities.Spawn<ShovelDebrisEffect>(new ShovelDebrisSpawn(result.TileCenter, direction));
        else if (BreakableTileEffectSpawn.Create(room, result.TileCenter, record.Effect) is { } effect)
            _entities.Spawn(effect);
        _roomView.QueueRedraw();
        _saveData.AddGashaMaturity(1);
        _playSound(SoundId.SndDig);
        return true;
    }
}

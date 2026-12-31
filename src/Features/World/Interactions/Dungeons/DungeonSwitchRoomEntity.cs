
namespace Oracles;

/// <summary>
/// Common PART_SWITCH $05 handler. The tile supplies the visible switch; this
/// invisible part owns item collision, wSwitchState, and the tile flip.
/// </summary>
internal sealed partial class DungeonSwitchRoomEntity : DungeonMechanicRoomEntity,
    IFixedRoomEntity, ISwordHittableRoomEntity, IPostObjectMeleeCollisionRoomEntity,
    IPostObjectItemCollisionRoomEntity, ISeedCollisionTarget,
    IObjectCollisionHeightRoomEntity, IRoomEntityLifetime,
    ISwitchHookHittableRoomEntity, INativePartHealthRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
    IScreenTransitionPreloadRoomEntity
{
    private string AssetRoot => _room.AssetRoot;

    private readonly DungeonMechanicDatabaseRecord _record;
    private readonly OracleRoomData _room;
    private readonly DungeonSwitchDatabase _data;
    private readonly OracleRuntimeState _runtime;
    private readonly Func<long> _animationTick;
    private readonly Action _roomTileChanged;
    private readonly Action<int> _playSound;
    private readonly Func<byte,byte,bool> _setTile;
    private int _hitLockout;
    private bool _pendingHit;
    private bool _initialized;
    private bool _healthCleared;
    public bool UpdatesDuringDialogue => !_initialized;
    public bool UpdatesDuringRoomEntityFreeze => !_initialized;
    internal bool CollisionEnabled => !Finished && !_healthCleared;
    public bool MeleeReportsContact => false; // LINKDMG_1c leaves ITEM_SWORD.var2a unchanged.
    public void ClearHealthAndCollision() => _healthCleared = true;
    private readonly OracleSaveData? _save;
    public bool Finished { get; private set; }

    public int CollisionZ => _data.SwitchCollisionZ;
    internal int PackedPosition { get; private set; }
    internal bool NativeInitialized => _initialized;
    internal bool NativeHitPending => _pendingHit;
    internal Vector2I NativeCollisionRadii => new(_data.SwitchRadiusX, _data.SwitchRadiusY);
    internal int NativeInvincibility => unchecked((byte)-_hitLockout);
    internal int SwitchMask => _record.SubId;
    internal int HitLockout => _hitLockout;
    internal Rect2 CollisionBounds => new(
        Position - new Vector2(_data.SwitchRadiusX, _data.SwitchRadiusY),
        new Vector2(_data.SwitchRadiusX * 2, _data.SwitchRadiusY * 2));

    internal DungeonSwitchRoomEntity(
        DungeonMechanicDatabaseRecord record,
        OracleRoomData room,
        DungeonSwitchDatabase data,
        OracleRuntimeState runtime,
        Func<long> animationTick,
        Action roomTileChanged,
        Action<int> playSound,
        Func<byte,byte,bool> setTile,
        OracleSaveData? save = null)
        : base(record, $"DungeonSwitch_{record.SubId:x2}_{record.Order}", NativeObjectPool.Part)
    {
        if (record.Id != PartId.Switch || record.SubId == 0)
            throw new ArgumentOutOfRangeException(nameof(record));
        _record = record;
        PackedPosition = record.PackedPosition;
        _room = room;
        _data = data;
        _runtime = runtime;
        _animationTick = animationTick;
        _roomTileChanged = roomTileChanged;
        _playSound = playSound;
        _setTile = setTile;
        _save = save;
        if (record.Group == 0 && save is null)
            throw new InvalidOperationException("Overworld PART_SWITCH $05 requires live save state.");

    }

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (!_initialized)
        {
            InitializePart();
            return;
        }
        // ENEMYDMG_34 writes $e4 to the signed invincibility counter. The
        // standard part update increments it through zero over 28 updates.
        if (_hitLockout > 0)
            _hitLockout--;
        if (_pendingHit || _healthCleared)
        {
            _pendingHit = false;
            Toggle();
        }
    }

    private void InitializePart()
    {
        _initialized = true;
        PackedPosition = _room.GetPackedPosition(Position);
        _healthCleared = false; // partCommon_standardUpdate reloads state-zero properties.
        _pendingHit = false;
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (!_initialized) InitializePart();
        return ScreenTransitionPresentation.Visible;
    }

    public bool ApplySwordHit(
        Rect2 hitbox,
        Vector2 sourcePosition,
        int damage,
        EnemyKnockbackStrength knockbackStrength,
        ICollection<RoomEntitySpawn> spawns)
    {
        TryQueueHit(hitbox, ItemCollisionType.L1Sword);
        // LINKDMG_1c does not mark ordinary enemy contact on ITEM_SWORD, so
        // this must not trigger Double-Edged Ring recoil or consume the hit.
        return false;
    }

    public bool ApplyItemCollision(
        RoomEntityItemCollision collision,
        Rect2 hitbox,
        Vector2 sourcePosition,
        int damage,
        ICollection<RoomEntitySpawn> spawns)
    {
        // PART_SWITCH's active-collision row includes thrown objects and the
        // sword beam, but excludes bombs.
        if (collision == RoomEntityItemCollision.SwordBeam)
            // Effect20 clears the beam's collision bit and delivers part
            // damage $ff through LINKDMG24, making ITEM_SWORD_BEAM clink/delete.
            return TryQueueHit(hitbox, ItemCollisionType.SwordBeam);
        if (collision == RoomEntityItemCollision.ThrownObject)
            TryQueueHit(hitbox, ItemCollisionType.ThrownObject);
        // thrown objects use effect26 / LINKDMG1c and remain active.
        return false;
    }

    public SeedHitResult ApplySeedHit(
        Rect2 hitbox,
        Vector2 sourcePosition,
        int seedItem,
        ICollection<RoomEntitySpawn> spawns) =>
        TryQueueHit(hitbox, seedItem == ItemId.MysterySeed ? ItemCollisionType.MysterySeed : seedItem - 0x20 + 0x1b)
            ? SeedHitResult.Activate
            : SeedHitResult.None;

    public SeedCollisionResponse ApplySeedCollision(Rect2 hitbox, Vector2 sourcePosition,
        SeedRecord seed, int collisionType, ICollection<RoomEntitySpawn> spawns) => TryQueueHit(hitbox, collisionType)
        ? new(true, seed.SeedItem == ItemId.MysterySeed ? SeedHitResult.ActivateRandomSeed : SeedHitResult.Activate, true)
        : default;

    public bool ApplySwitchHookHit(SwitchHookItem hook, Vector2 linkPosition)
    {
        if (!RoomEntityManager.ObjectCollisionZOverlaps(CollisionZ, hook.ZHigh, 7) ||
            !TryAcceptHit(hook.CollisionBounds, ItemCollisionType.SwitchHook)) return false;
        // collisionEffect26 writes var2a=$8d / invincibility=$e4 on the
        // collision pass. The next part update increments $e4 before switch.s
        // toggles the bit; subsequent interactions see it on that update.
        _pendingHit = true;
        hook.NotifyObjectCollision(); // Part.var3e=$08 retracts without a clink.
        return true;
    }

    private bool TryAcceptHit(Rect2 hitbox, int itemCollision)
    {
        int lockout = _data.HitLockout(itemCollision);
        if (!CollisionEnabled || _pendingHit || _hitLockout != 0 || lockout < 0 ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(CollisionBounds,hitbox))
            return false;
        _hitLockout = lockout;
        return true;
    }

    private bool TryQueueHit(Rect2 hitbox, int itemCollision)
    {
        if (!TryAcceptHit(hitbox, itemCollision)) return false;
        // the collision pass publishes Part.var2a bit7. Only the following
        // eligible partCommon_standardUpdate dispatches switch.s with JUST_HIT.
        _pendingHit = true;
        return true;
    }

    private void Toggle()
    {
        byte switchState = _runtime.ReadField(
            "wSwitchState");
        switchState ^= (byte)SwitchMask;
        _runtime.SetField(
            "wSwitchState", switchState);
        if (_record.Group == 0)
        {
            // switch.s writes the visible $9e tile, then clears only the
            // logical layout byte before deleting the one-shot part.
            SetSwitchTile(_data.OverworldSwitchOnTile);
            _room.SetPositionTileAndCollision(Position, 0,
                _room.GetTerrainInfo(Position).Collision,
                _animationTick(), preserveRenderedTile: true);
            _save!.SetRoomFlag(_record.Group, _record.Room, OracleSaveData.RoomFlag40);
            Finished = true;
        }
        else SetSwitchTile(
            (switchState & SwitchMask) != 0
                ? _data.SwitchOnTile
                : _data.SwitchOffTile);
        _playSound(_data.SwitchSound);
    }

    private void SetSwitchTile(int tile)
    {
        // switch.s changes wSwitchState before setTile. Queue rejection
        // leaves the old tile but still consumes the hit and plays its cue.
        if (_setTile((byte)PackedPosition,(byte)tile)) _roomTileChanged();
    }
}

internal sealed record DungeonSwitchSpawn(DungeonMechanicDatabaseRecord Record) : RoomEntitySpawn;

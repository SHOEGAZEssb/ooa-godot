
namespace Oracles;

/// <summary>
/// PART_LIGHTABLE_TORCH $06. Permanent torches retire on ignition, timed ones
/// disable hit detection until the shared quarter-rate clock extinguishes them.
/// </summary>
internal sealed partial class LightableTorchRoomEntity : Node2D,
    IRoomEntity, IFixedRoomEntity, ISeedCollisionTarget, IObjectCollisionHeightRoomEntity, IRoomEntityLifetime,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, IScreenTransitionPreloadRoomEntity
{
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    private readonly LightableTorchState _state;
    private readonly LightableTorchDatabase _data;
    private readonly Action<int> _playSound;
    private readonly Action<byte,byte> _setTile;
    private bool _initialized;
    private bool _hit;
    private readonly int? _litQuarterTicks;
    private readonly byte _litTile;
    private int _remaining;

    public Node2D Node => this;
    public bool Finished { get; private set; }
    internal bool Initialized => _initialized;
    public bool UpdatesDuringDialogue => !_initialized;
    public bool UpdatesDuringRoomEntityFreeze => !_initialized;
    internal int PackedPosition { get; }
    internal bool HitPending => _hit;
    public int CollisionZ => 0; // native getFreePartSlot clears the torch's Z bytes.
    internal Rect2 CollisionBounds => new(
        Position - new Vector2(_data.TorchRadiusX, _data.TorchRadiusY),
        new Vector2(_data.TorchRadiusX * 2, _data.TorchRadiusY * 2));

    internal LightableTorchRoomEntity(
        LightableTorchState state,
        int packedPosition,
        LightableTorchDatabase data,
        Action<int> playSound,
        Action<byte,byte> setTile, int group, int? litQuarterTicks = null)
    {
        _state = state;
        _litQuarterTicks = litQuarterTicks;
        // only permanent PART $06:$00 checks wActiveGroup before setTile.
        _litTile = (byte)(group == 0 && litQuarterTicks is null ? data.OverworldLitTile : data.LitTile);
        _data = data;
        _playSound = playSound;
        _setTile = setTile;
        PackedPosition = packedPosition;
        Position = PositionFromPacked(packedPosition);
        Name = $"LightableTorch_{packedPosition:x2}";
    }

    public void SetTransitionDrawOffset(Vector2 offset) { }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        _initialized = true;
        Visible = false;
        return ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!_initialized)
        {
            _initialized = true;
            return;
        }
        if (_remaining != 0)
        {
            const int quarterRateMask = 3;
            if ((frame.Player.Inventory.RuntimeState.FrameCounter & quarterRateMask) != 0 || --_remaining != 0) return;
            _state.DecrementLitCount();
            _setTile((byte)PackedPosition, (byte)_data.UnlitTile);
            return;
        }
        if (!_hit || Finished)
            return;

        _state.IncrementLitCount();
        _playSound(_data.LightSound);
        _setTile((byte)PackedPosition, _litTile);
        if (_litQuarterTicks is int duration)
        {
            _remaining = Math.Max(1, duration);
            _hit = false;
        }
        else Finished = true;
    }

    public SeedHitResult ApplySeedHit(
        Rect2 hitbox,
        Vector2 sourcePosition,
        int seedItem,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (seedItem != ItemId.EmberSeed || !_initialized || _hit || _remaining != 0 || Finished ||
            !hitbox.Intersects(CollisionBounds))
            return SeedHitResult.None;
        _hit = true;
        return SeedHitResult.Consume;
    }

    public SeedCollisionResponse ApplySeedCollision(Rect2 hitbox,Vector2 sourcePosition,
        SeedRecord seed,int collisionType,ICollection<RoomEntitySpawn> spawns)
    {
        // PART$06's mask enables only Ember$1b. The ordered post-object
        // scan checks native Z/byte XY before publishing effect$20; flying
        // seeds above the torch cannot light it in the legacy item pass.
        if (collisionType != _data.TorchItemCollision || !_initialized || _hit || _remaining != 0 || Finished ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(CollisionBounds,hitbox)) return default;
        _hit = true;
        return new(true,SeedHitResult.Activate,true);
    }


    private static Vector2 PositionFromPacked(int packedPosition) => new(
        (packedPosition & 0x0f) * OracleRoomData.MetatileSize + 8,
        (packedPosition >> 4) * OracleRoomData.MetatileSize + 8);
}

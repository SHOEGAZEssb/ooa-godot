
namespace Oracles;

/// <summary>PART_BLUE_ENERGY_BEAD $53, inward/outward swirl (var32).</summary>
internal sealed partial class BlueEnergyBeadRoomEntity : DungeonInteractionVisualEntity,
    IRoomEntity, IFixedRoomEntity, IRoomEntityLifetime, IUpdatesDuringDialogueRoomEntity,
    IUpdatesDuringRoomEntityFreeze, INativePartHealthRoomEntity,
    IAlwaysUpdateDuringScreenTransitionRoomEntity, INativeObjectGraphicsInitialization, INativePartSlotRoomEntity
{
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    private readonly OracleRandom _random;
    private readonly OracleRuntimeState _runtime;
    private readonly Vector2I _center;
    private readonly bool _outgoing;
    private OracleObjectPosition _position;
    private int _slotAddress, _nativeDirection;
    internal int Index { get; }
    internal bool Initialized { get; private set; }
    internal bool FlightActive { get; private set; }
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => !Initialized && !Finished
        ? PartGraphicsHeaders.For(AssetRoot).Get(PartId.BlueEnergyBead) : null;
    internal int Delay { get; private set; }
    internal byte Duration { get; private set; }
    internal Vector2 PrecisePosition => _position.PrecisePosition;
    // The part's center Y is retained in var30 throughout every flight.
    internal int NativeCenterY => _center.Y;
    internal int NativeCenterX => _center.X;
    internal int NativeSwirlDirection => _outgoing ? 1 : 0;
    internal int NativeSpeed => BlueEnergyBeadDatabase.For(AssetRoot).Speed;
    internal int NativeAngle => (Index * 4) ^ 0x10;
    internal int NativeDirection => _nativeDirection;
    internal int NativeAnimationCounter => AnimationCounter;
    internal int NativeAnimationParameter => AnimationParameter;
    internal int? NativeAnimationPointer => Initialized ? AnimationNativeCursor : null;
    internal int NativeVisibleFlags { get; private set; }
    // partData $53 has only palette bits; partCode53 never changes them.
    internal int NativeRenderOamFlags => AnimationBasePalette;
    public Node2D Node => this;
    public bool Finished { get; private set; }
    // State0 sets enabled bit7: updateParts retains these even under text,
    // scroll, or wDisabledObjects. State0 itself is always eligible too.
    public bool UpdatesDuringDialogue => true;
    public bool UpdatesDuringRoomEntityFreeze => true;
    public void ClearHealthAndCollision() { } // partCode53 never checks status.

    // blueEnergyBead.s sets enabled bit7; setPartsEnabledTo2 preserves it.
    public void UpdateDuringScreenTransition(RoomEntityFrame frame) => UpdateFrame(frame, []);

    internal BlueEnergyBeadRoomEntity(int index, Vector2 center, byte duration,
        DungeonInteractionVisual visual, OracleRandom random, OracleRuntimeState runtime,bool outgoing=false)
    {
        AssetRoot = visual.AssetRoot;
        Index = index; Duration = duration; _random = random; _runtime = runtime;_outgoing=outgoing;
        _center = new(OracleObjectPosition.HighByte(center.X), OracleObjectPosition.HighByte(center.Y));
        // partCommon_standardUpdate loads animation zero on the first
        // admitted visit, not when the producer allocates the slot.
        InitializeVisual(visual, Vector2.Zero, index, deferAnimationInitialization: true,
            nativeAnimationCursors: BlueEnergyBeadDatabase.For(AssetRoot).NativeAnimationCursors(visual));
        Name = $"BlueEnergyBead_53_{index:x2}";
        ZIndex = ObjectDrawPriority.FixedHighPriorityZIndex; // objectSetVisible preserves low bits0.
        Visible = false;
    }

    public void BindPartSlot(int slot)
    {
        _slotAddress = 0xd0c0 + slot * 0x100;
        // getFreePartSlot publishes enabled=$01 before the state-zero visit.
        _runtime.SetWramByte(_slotAddress, 1);
    }

    public void OnRetired() => Retire();

    private void Retire()
    {
        if (Finished) return;
        // partDelete clears the page immediately, before the next slot
        // allocation can reuse it. Late removal must not clear a successor.
        if (_slotAddress != 0)
            for (int offset = 0; offset < 0x40; offset++) _runtime.SetWramByte(_slotAddress + offset, 0);
        Finished = true;
        SetNativeVisibility(false);
    }

    private void SetNativeVisibility(bool visible)
    {
        NativeVisibleFlags = visible ? NativeVisibleFlags | 0x80 : NativeVisibleFlags & 0x7f;
        Visible = visible;
    }

    internal override void ClearNativeScrollVisibility()
    {
        NativeVisibleFlags = 0;
        base.ClearNativeScrollVisibility();
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        var data = BlueEnergyBeadDatabase.For(AssetRoot);
        if (!Initialized)
        {
            // partLoadGraphicsAndProperties tail-calls partSetAnimation(0)
            // before partCode53's state-zero handler. The first flight
            // later selects its direction-specific animation.
            SetAnimation(0);
            Initialized = true;
            _runtime.SetWramByte(_slotAddress, (byte)(_runtime.ReadWramByte(_slotAddress) | 0x80));
            _runtime.SetWramByte(data.DeleteAddress, 0);
            ResetDelay();
            return;
        }
        if (_runtime.ReadWramByte(data.DeleteAddress) != 0 ||
            Duration != 0xff && --Duration == 0)
        {
            Retire(); return;
        }
        // partCode53 branches on substate ($c5), not the sprite's
        // visible byte. Scroll draw rejection can hide a live flight.
        if (!FlightActive)
        {
            if (--Delay != 0) return;
            SetAnimation(Index+(_outgoing?8:0));
            // objectSetPositionInCircleArc writes only xh/yh. Fractions from
            // the previous flight survive; the initial allocation has zeroes.
            if (!_outgoing) _nativeDirection = Index * 4;
            var offset = _outgoing?Vector2I.Zero:NativeObjectMovement.CircleArcOffset(_runtime, data.Radius, _nativeDirection);
            _position = new(
                (ushort)((((_center.Y + offset.Y) & 255) << 8) | (_position.YFixed & 255)),
                (ushort)((((_center.X + offset.X) & 255) << 8) | (_position.XFixed & 255)));
            Position = _position.PixelPosition;
            FlightActive = true;
            SetNativeVisibility(true);
            return;
        }
        _position = NativeObjectMovement.ApplySpeed(_runtime, _position, NativeSpeed, NativeAngle);
        Position = _position.PixelPosition;
        AdvanceAnimation();
        if (AnimationParameter == 0xff) { FlightActive = false; SetNativeVisibility(false); ResetDelay(); }
        QueueRedraw();
    }

    private void ResetDelay() => Delay = (_random.Next().Value & BlueEnergyBeadDatabase.For(AssetRoot).DelayMask) + 1;
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);
}

internal sealed record BlueEnergyBeadSpawn(int Index, Vector2 Center, byte Duration,bool Outgoing=false) : RoomEntitySpawn;

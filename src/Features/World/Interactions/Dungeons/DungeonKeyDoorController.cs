
namespace Oracles;

/// <summary>
/// Key blocks $1e immediately set flag $80 and become floor. Doors $70-$77 record both adjacent rooms and
/// animate for six updates. Only small keys are consumed.
/// </summary>
public partial class DungeonKeyDoorController : Node
{
    private string AssetRoot => _rooms.AssetRoot;

    private readonly RoomSession _rooms;
    private readonly InventoryState _inventory;
    private readonly RoomEntityManager _entities;
    private readonly TreasureDatabase _treasures;
    private DungeonKeyBlockDatabase? _keyBlocksSourceCache;
    private DungeonKeyBlockDatabase _keyBlocks => _keyBlocksSourceCache ??= new(AssetRoot);
    private readonly Func<long> _animationTick;
    private readonly Action<int> _playSound;
    private int _pushCounter { get => _rooms.TilePushCounter; set => _rooms.TilePushCounter = unchecked((byte)value); }
    private bool _opening;
    private bool _released;
    private bool _outgoing;
    private int _openingCounter;
    private double _openingTicks;
    private Vector2 _doorCenter;
    private DungeonKeyDoorDatabaseRecord _door;
    private OpeningState _openingState;
    private enum OpeningState { Initialize, Script, Ready, Animate, ScriptEnd }

    public event Action<string>? MessageRequested;

    internal bool Opening => _opening;
    internal int RemainingPushFrames => _pushCounter;
    internal int OpeningCounter => _openingCounter;
    // INTERAC_DOOR_CONTROLLER uses the reserved D040 lane, with a packed
    // position before state zero converts it to the full tile center.
    internal int NativeEnabled => !_opening ? 0 : _outgoing ? 2 : 1;
    internal int NativeState => _openingState switch
    {
        OpeningState.Initialize => 0,
        OpeningState.Script or OpeningState.ScriptEnd => 1,
        _ => 2
    };
    internal int NativeSubstate => _openingState == OpeningState.Animate ? 1 : 0;
    internal int NativeAngle => _door.NativeAngle;
    private DungeonPuzzleDatabase? _nativeDoorScripts;
    internal int? NativePackedPosition => _openingState == OpeningState.Initialize ? null : _rooms.CurrentRoom.GetPackedPosition(_doorCenter);
    internal int? NativeScriptCursor
    {
        get
        {
            if (_openingState == OpeningState.Initialize) return null;
            // State0 installs doorOpenerScript; incstate yields with its
            // continuation at scriptend, kept throughout the state2 animation.
            var scripts = _nativeDoorScripts ??= new(AssetRoot);
            int entry = scripts.MinecartShutterEntry(0);
            return scripts.ShutterCursor(entry + (_openingState == OpeningState.Script ? 0 : 1));
        }
    }
    internal Vector2 NativePosition => _openingState == OpeningState.Initialize
        ? new Vector2(0, _rooms.CurrentRoom.GetPackedPosition(_doorCenter)) : _doorCenter;

    public DungeonKeyDoorController(
        RoomSession rooms,
        InventoryState inventory,
        RoomEntityManager entities,
        TreasureDatabase treasures,
        Func<long> animationTick,
        Action<int> playSound)
    {
        _rooms = rooms;
        _inventory = inventory;
        _entities = entities;
        _treasures = treasures;
        _animationTick = animationTick;
        _playSound = playSound;
        _entities.ReservedKeyDoor = this;
        _rooms.RoomChanged += RoomChanged;
        TreeExiting += ReleaseRuntime;
    }
    private void RoomChanged(int group,OracleRoomData room) { if (!_outgoing) Cancel(); }
    internal void ReleaseRuntime()
    {
        if (_released) return;
        _released=true;
        _rooms.RoomChanged-=RoomChanged;
        TreeExiting-=ReleaseRuntime;
    }

    private int DefaultPushCounter => _keyBlocks.Record.PushCounter;

    public void UpdatePushAttempt(
        Vector2 linkPosition,
        Vector2I facing,
        Vector2 movementInput)
    {
        if (_released) return;
        if (!InteractableTilePushGeometry.TryGetCardinalInput(
                movementInput, out Vector2I direction) ||
            !InteractableTilePushGeometry.IsAlignedForPush(linkPosition) ||
            !TryGetFrontTile(
                linkPosition, facing, out _,
                out Vector2 center, out byte tile))
        {
            ResetPushCounter();
            return;
        }

        DungeonKeyBlockDatabaseRecord keyBlock = _keyBlocks.Record;
        int activeCollisions = _rooms.CurrentRoom.ActiveCollisions;
        if (tile == keyBlock.ClosedTile &&
            _keyBlocks.SupportsActiveCollisions(activeCollisions))
        {
            _pushCounter--;
            if (_pushCounter == 0)
                TryOpenKeyBlock(center, keyBlock);
            return;
        }

        if (!_rooms.KeyDoors.TryGet(
                activeCollisions, tile,
                out DungeonKeyDoorDatabaseRecord door))
        {
            ResetPushCounter();
            return;
        }

        // nextToKeyDoor calls decPushingAgainstTileCounter, then decrements
        // the same byte once more when it is still nonzero. The imported
        // initial value is 20, so a continuously pushed door activates on
        // the tenth original update.
        int counter = _pushCounter;
        bool expired = PushingAgainstTileCounter.DecrementTwiceToZero(ref counter);
        _pushCounter = counter;
        if (!expired)
            return;

        TryOpen(center, door);
    }

    public override void _PhysicsProcess(double delta) => Advance(delta);

    internal void Advance(double delta, Player? player = null, bool interactionsDisabled = false)
    {
        if (_released) return;
        if (!_opening || _outgoing || delta <= 0.0)
            return;

        _openingTicks += delta * FixedUpdateClock.UpdatesPerSecond;
        while (_opening && _openingTicks >= 1.0)
        {
            _openingTicks -= 1.0;
            bool text = _entities.TextActiveSource();
            if (_entities.SwitchHook?.ExchangeState == 2 ||
                _openingState != OpeningState.Initialize && (text || interactionsDisabled))
                continue;
            bool scriptPaused = text || player?.IsDying == true;
            if (_openingState is OpeningState.Initialize or OpeningState.Script)
            {
                // INTERAC$1e:$00 initializes, then executes incstate. That
                // script command yields; state2 starts on the next update.
                _openingState = scriptPaused ? OpeningState.Script : OpeningState.Ready;
                continue;
            }
            if (_openingState == OpeningState.ScriptEnd)
            {
                if (!scriptPaused) _opening = false;
                continue;
            }
            if (_entities.DoorPaletteFadeActive) continue;
            if (_openingState == OpeningState.Ready)
            {
                // @state2Substate0 skips animation if another interaction has
                // already cleared collision. Holes also count as passable.
                if (!_rooms.CurrentRoom.IsSolid(_doorCenter))
                {
                    _openingState = OpeningState.ScriptEnd;
                    if (!scriptPaused) _opening = false;
                    continue;
                }
                _rooms.CurrentRoom.SetInterleavedMetatile(
                    _doorCenter, _door.OpenTile, _door.ClosedTile,
                    InteractableTilePushGeometry.DirectionIndex(_door.Direction), _animationTick());
                PlayDoorSoundIfVisible();
                _openingCounter = _door.DoorFrameWait;
                _openingState = OpeningState.Animate;
                continue;
            }
            _openingCounter--;
            if (_openingCounter != 0)
                continue;

            // doorController.s @setTileAndPlaySound can reject its final
            // collision/graphics write while retaining the interleaved layout.
            _rooms.TrySetTile((byte)_rooms.CurrentRoom.GetPackedPosition(_doorCenter),_door.OpenTile);
            PlayDoorSoundIfVisible();
            _openingState = OpeningState.ScriptEnd;
            if (!scriptPaused) _opening = false;
        }
    }

    internal void Cancel()
    {
        _opening = false;
        _outgoing = false;
        _openingCounter = 0;
        _openingTicks = 0.0;
    }

    internal void BeginScreenTransition() => _outgoing = _opening;

    internal void UpdateDuringScreenTransition()
    {
        // setInteractionsEnabledTo2 includes reserved0. Scroll mode$08
        // dispatches only state0, whose handler deletes enabled02 first.
        if (_outgoing && _openingState == OpeningState.Initialize) Cancel();
    }

    internal void FinishScreenTransition()
    {
        if (_outgoing) Cancel();
    }

    private void PlayDoorSoundIfVisible()
    {
        if (OracleObjectMath.IsInsideOriginalScreenBoundary(_entities.WorldToScreen(_doorCenter)))
            _playSound(_door.DoorSound);
    }

    private bool TryGetFrontTile(
        Vector2 linkPosition,
        Vector2I direction,
        out int position,
        out Vector2 center,
        out byte tile)
    {
        OracleRoomData room = _rooms.CurrentRoom;
        Vector2 frontPoint = linkPosition +
            InteractableTilePushGeometry.FrontTileOffset(direction);
        position = room.GetPackedPosition(frontPoint);
        int tileX = position & 0x0f;
        int tileY = position >> 4;
        center = new Vector2(
            tileX * OracleRoomData.MetatileSize + 8,
            tileY * OracleRoomData.MetatileSize + 8);
        tile = room.GetMetatile(frontPoint);
        return tile != 0xff;
    }

    // interactableTiles.s:checkAndDecKeyCount tests the free unlock before
    // wDungeonIndex. A locked cave exit can therefore open outside a dungeon.
    private bool CheckAndUseKey(bool bossKey)
    {
        if (_rooms.CanUnlockWithoutKey) return true;
        int dungeon = _rooms.CurrentDungeonIndex;
        if (dungeon < 0) return false;
        return bossKey ? _inventory.HasDungeonBossKey(dungeon) : _inventory.TryUseDungeonSmallKey(dungeon);
    }

    private void TryOpenKeyBlock(
        Vector2 center,
        DungeonKeyBlockDatabaseRecord keyBlock)
    {
        if (!CheckAndUseKey(bossKey: false))
        {
            if (_rooms.PrepareTileInfoMessage(keyBlock.NoKeyTextId) is { } message)
                MessageRequested?.Invoke(message);
            ResetPushCounter();
            return;
        }

        TryCreateKeySprite(center, keyBlock.KeyGraphic, keyBlock.ClosedTile);
        // nextToKeyBlock uses setTile. A full changed-tile queue rejects the
        // live floor write but does not undo the key debit, flag or effects.
        _rooms.TrySetTile((byte)_rooms.CurrentRoom.GetPackedPosition(center),keyBlock.OpenTile);
        _playSound(keyBlock.OpenSound);
        _rooms.SaveData.SetRoomFlag(
            _rooms.ActiveGroup,
            _rooms.CurrentRoom.Id,
            keyBlock.RoomFlag);
        // nextToKeyBlock tries these allocations independently, key first.
        // Failure does not undo the key debit, floor tile or room flag.
        if (_entities.InteractionSlotAvailable)
            _entities.Spawn<StationaryDebrisEffect>(new PuzzlePuffSpawn(center, keyBlock.PuffSound));
        ResetPushCounter();
    }

    private void TryOpen(
        Vector2 center,
        DungeonKeyDoorDatabaseRecord door)
    {
        if (!CheckAndUseKey(door.UsesBossKey))
        {
            if (_rooms.PrepareTileInfoMessage(door.NoKeyTextId) is { } message)
                MessageRequested?.Invoke(message);
            ResetPushCounter();
            return;
        }

        // nextToKeyDoor checks reserved INTERACTION0 only after key debit.
        // A busy opener skips new effects/flags but still resets the push timer.
        if (_opening)
        {
            ResetPushCounter();
            return;
        }

        int group = _rooms.ActiveGroup;
        int room = _rooms.CurrentRoom.Id;
        // bank0.setRoomFlagsForUnlockedKeyDoor only writes the current flag
        // outside a dungeon. A warp exit has no adjacent dungeon cell.
        int? oppositeRoom = null;
        if (_rooms.CurrentDungeonIndex >= 0)
        {
            if (!_rooms.TryGetNeighbor(door.Direction, out int neighbor))
                throw new InvalidOperationException(
                    $"Dungeon-key door ${door.ClosedTile:x2} in room {group:x1}:{room:x2} " +
                    "has no matching dungeon-layout neighbor.");
            oppositeRoom = neighbor;
        }
        _rooms.SaveData.SetRoomFlag(group, room, door.RoomFlag);
        if (oppositeRoom is int otherSide)
            _rooms.SaveData.SetRoomFlag(group, otherSide, door.OppositeRoomFlag);
        TryCreateKeySprite(center, door.KeyGraphic, door.ClosedTile);

        _doorCenter = center;
        _door = door;
        _openingState = OpeningState.Initialize;
        _openingCounter = 0;
        _openingTicks = 0.0;
        _opening = true;
        ResetPushCounter();
    }

    private void TryCreateKeySprite(Vector2 center, int graphic, byte sourceTile)
    {
        // createKeySpriteInteraction returns on getFreeInteractionSlot failure.
        if (_entities.InteractionSlotAvailable)
            _entities.Spawn<DungeonKeyUseEffect>(new DungeonKeyUseSpawn(center, _treasures.GetObjectVisual(graphic), sourceTile));
    }

    private void ResetPushCounter()
    {
        _pushCounter = DefaultPushCounter;
    }

}


namespace Oracles;

/// <summary>
/// Native state machine for interaction $dc:$02 and CUTSCENE_D2_COLLAPSE.
/// The controller arms on room entry, observes the shared Bracelet parent,
/// and restores roomGfxChanges.roomTileChangesAfterLoad00 on later loads.
/// </summary>
internal sealed class WingDungeonCollapseEvent : IRoomEntryEvent,
    IUpdatesDuringDialogueRoomEvent
{
    private readonly RoomEventContext _context;
    private readonly WingDungeonCollapseDatabase _database = RoomEventSourceData.Shared.WingCollapse;
    private readonly WingDungeonCollapseRecord _record;
    private readonly Action _startRemoteMakuWarning;
    private WingDungeonCollapseStage _stage;
    private int _counter;
    private int _phase;
    private DustPuffEmitterRoomEntity? _dust;
    private IRoomEntity? _exclamation;
    private readonly NativeScriptInputControl _inputControl;

    internal WingDungeonCollapseEvent(
        RoomEventContext context,
        Action startRemoteMakuWarning)
    {
        _context = context;
        _record = _database.Record;
        _startRemoteMakuWarning = startRemoteMakuWarning;
        _inputControl = new(context.Entities.RuntimeState);
    }

    public bool HasState => _stage is not (
        WingDungeonCollapseStage.Inactive or
        WingDungeonCollapseStage.Completed);
    public bool BlocksGameplay => _stage is not (
        WingDungeonCollapseStage.Inactive or
        WingDungeonCollapseStage.AwaitingRockLift or
        WingDungeonCollapseStage.AwaitingPickup or
        WingDungeonCollapseStage.Completed);
    internal WingDungeonCollapseStage Stage => _stage;
    internal int Counter => _counter;
    internal int Phase => _phase;
    internal int DustCounter => _dust is { Finished: false } ? _dust.Counter : 0;
    internal bool NativeActive => _context.Entities.RuntimeState.ReadWramByte(NativeCutsceneRequest.IndexAddress) == 0x1a;
    public bool RequiresRoomEventUpdate => false;
    public bool OwnsGameLogic => NativeActive;
    public bool SuppressesStatusBar => NativeActive;
    public bool SuppressesNormalMenuDispatch => NativeActive;
    internal WingDungeonCollapseRecord Record => _record;
    internal IReadOnlyList<WingDungeonCollapseMapRecord> Maps => _database.Maps;

    public bool Matches(int group, OracleRoomData room) =>
        group == _record.Group &&
        room.Id == _record.Room &&
        !_context.Rooms.SaveData.HasRoomFlag(
            group, room.Id, _record.RoomFlag);

    public void Start(OracleRoomData room)
    {
        Cancel();
        if (room.Id != _record.Room ||
            _context.Rooms.ActiveGroup != _record.Group)
        {
            throw new InvalidOperationException(
                $"Wing Dungeon collapse cannot arm in " +
                $"{_context.Rooms.ActiveGroup:x}:{room.Id:x2}.");
        }
        _stage = WingDungeonCollapseStage.AwaitingRockLift;
        // The placed interaction owns the native page and state-zero gate.
        _context.Entities.EntityAdapters<WingDungeonCollapseRoomEntity>().SingleOrDefault()?.ArmGate();
    }

    internal void RestoreCollapsedEntrance(int group, OracleRoomData room)
    {
        if (group != _record.Group || room.Id != _record.Room ||
            !_context.Rooms.SaveData.HasRoomFlag(
                group, room.Id, _record.RoomFlag))
        {
            return;
        }
        ApplyFinalRoomState(room);
    }

    internal void OnTileLifted(BraceletTileLifted lifted)
    {
        if (_stage != WingDungeonCollapseStage.AwaitingRockLift ||
            !MatchesLift(lifted))
        {
            return;
        }
        if (lifted.ReplacementTile != _record.GroundTile ||
            _context.Rooms.CurrentRoom.GetMetatile(lifted.Position) !=
                _record.GroundTile)
        {
            throw new InvalidOperationException(
                "Room 0:83 interaction $dc:$02 did not observe rock $c3 " +
                "being replaced by standard ground $3a.");
        }

        ObserveTriggerTile();
    }

    // The state-zero interaction checks the tile each visit, including when
    // the ground is exposed by a source other than the Bracelet callback.
    internal void ObserveTriggerTile()
    {
        if (_stage != WingDungeonCollapseStage.AwaitingRockLift) return;
        Vector2 position = new(_record.X, _record.Y);
        if (_context.Rooms.CurrentRoom.GetMetatile(position) != _record.GroundTile) return;
        _context.Rooms.CurrentRoom.SetPositionTileAndCollision(
            position,
            (byte)_record.DugTile,
            null,
            _context.AnimationTick());
        _context.RoomView.QueueRedraw();
        _stage = WingDungeonCollapseStage.AwaitingPickup;
    }

    internal void TryBeginPickup()
    {
        if (_stage != WingDungeonCollapseStage.AwaitingPickup ||
            _context.Player.NativeBraceletGrabState != 0x83) return;

        // $dc state1 is visited after Link's entire update, not at the
        // earlier Bracelet parent callback. Its direction survives the
        // current movement/animation visit.
        _context.Player.Face(Vector2I.Right);
        _counter = _record.PickupWait;
        if (!_context.Player.NativeScriptLinkCollisionsEnabled) return;
        _inputControl.SetDisabledObjects(1);
        _inputControl.SetMenuDisabled(1);
        // INTERAC$dc:02 and CUTSCENE_D2_COLLAPSE only disable the
        // normal handler; neither replaces the physical Link ID/state.
        _context.Player.BeginCutsceneControl(interruptBracelet: false, owner: this,
            retainsNativeNormalDispatch: true);
        // Original resetLinkInvincibility also clears collisionType and
        // contact/recoil registers; the mask retains them until Link resumes.
        _context.Player.ResetLinkInvincibility();
        _context.Sound.PlaySound(SoundId.SndCtrlStopMusic);
        _stage = WingDungeonCollapseStage.PickupWait;
    }

    internal void AdvancePlacedInteraction()
    {
        switch (_stage)
        {
            case WingDungeonCollapseStage.PickupWait:
                if (--_counter == 0) BeginPreCollapseShake();
                break;
            case WingDungeonCollapseStage.PreCollapseShake:
                _context.Entities.BeginScreenShake(_record.PreCollapseShake);
                if (--_counter == 0)
                {
                    _stage = WingDungeonCollapseStage.CollapseStart;
                    _context.Entities.RuntimeState.SetField("wCutsceneTrigger", 0x1a);
                }
                break;
        }
    }

    internal void AdvanceBeforeObjects()
    {
        if (NativeActive) UpdateFrame();
    }

    public void UpdateFrame()
    {
        switch (_stage)
        {
            case WingDungeonCollapseStage.AwaitingRockLift:
            case WingDungeonCollapseStage.AwaitingPickup:
            case WingDungeonCollapseStage.Inactive:
            case WingDungeonCollapseStage.Completed:
            case WingDungeonCollapseStage.PickupWait:
            case WingDungeonCollapseStage.PreCollapseShake:
                return;

            case WingDungeonCollapseStage.CollapseStart:
                BeginCollapse();
                return;

            case WingDungeonCollapseStage.InitialWait:
                if (--_counter == 0)
                {
                    BeginDust();
                    _stage = WingDungeonCollapseStage.FirstPhase;
                }
                return;

            case WingDungeonCollapseStage.FirstPhase:
                _context.Entities.BeginScreenShake(_record.CollapseShake);
                ApplyPhase(0);
                _context.Sound.PlaySound(SoundId.SndDoorClose);
                _phase = 1;
                _counter = _record.PhaseWait;
                _stage = WingDungeonCollapseStage.PhaseWait;
                return;

            case WingDungeonCollapseStage.PhaseWait:
                _context.Entities.BeginScreenShake(_record.CollapseShake);
                if (--_counter != 0)
                    return;
                ApplyPhase(_phase);
                _context.Sound.PlaySound(SoundId.SndDoorClose);
                if (_phase == _database.Maps.Count - 1)
                {
                    _counter = _record.FinalWait;
                    _stage = WingDungeonCollapseStage.FinalWait;
                    return;
                }
                _phase++;
                _counter = _record.PhaseWait;
                return;

            case WingDungeonCollapseStage.FinalWait:
                if (--_counter == 0)
                    _stage = WingDungeonCollapseStage.Finish;
                return;

            case WingDungeonCollapseStage.Finish:
                Finish();
                return;

            default:
                throw new InvalidOperationException(
                    $"Unsupported Wing Dungeon collapse stage {_stage}.");
        }
    }

    public void UpdateDuringDialogueFrame() => UpdateFrame();

    public void Cancel()
    {
        if (BlocksGameplay)
            _context.Player.EndCutsceneControl(this);
        if (_exclamation is not null && _context.Entities.InteractionSlots.IndexOf(_exclamation) >= 0)
            _context.Entities.RetireEntity(_exclamation);
        _exclamation = null;
        if (_dust is not null && _context.Entities.InteractionSlots.IndexOf(_dust) >= 0)
            _context.Entities.RetireEntity(_dust);
        _dust = null;
        _inputControl.Cancel();
        if (NativeActive) _context.Entities.RuntimeState.SetWramByte(NativeCutsceneRequest.IndexAddress, 1);
        if (_context.Entities.RuntimeState.ReadField("wCutsceneTrigger") == 0x1a)
            _context.Entities.RuntimeState.SetField("wCutsceneTrigger", 0);
        _stage = WingDungeonCollapseStage.Inactive;
        _counter = 0;
        _phase = 0;
        _context.Player.EndCutsceneControl(this);
    }

    private void BeginPreCollapseShake()
    {
        _exclamation = _context.Entities.TryCreateExclamation(
            new Vector2(_record.X, _record.Y - 8), _record.ExclamationFrames);
        // Keep the native held child alive until its next ITEM dispatch.
        _context.Player.DropHeldItemsForScript();
        _context.Player.ClearNativeItemParents();
        _counter = _record.ExclamationFrames;
        _stage = WingDungeonCollapseStage.PreCollapseShake;
    }

    private void BeginCollapse()
    {
        OracleSaveData save = _context.Rooms.SaveData;
        save.SetRoomFlag(_record.Group, _record.Room, _record.RoomFlag);
        save.SetRoomFlag(_record.Group, _record.LinkedRoom, _record.LinkedRoomFlag);
        // func_7168 state0's reloadTileMap restores scroll mode 1
        // before updateAllObjects and its two-axis camera RNG pass.
        _context.Transitions.RestoreNativeTilemapScreenState();
        _counter = _record.CollapseInitialWait;
        _stage = WingDungeonCollapseStage.InitialWait;
    }

    private void BeginDust()
    {
        _dust = _context.Entities.TryAllocateInteraction(() => new DustPuffEmitterRoomEntity(
            _context.Entities, new Vector2(_record.DustX, _record.DustY), _record.DustFrames, _record.DustInterval));
    }

    private void ApplyPhase(int phase)
    {
        WingDungeonCollapseMapRecord map = _database.Maps[phase];
        OracleRoomData room = _context.Rooms.CurrentRoom;
        if (phase == _database.Maps.Count - 1)
            ApplyFinalRoomState(room);
        else
            room.SetBackgroundSubtileRectangle(
                FacadeTopLeft(),
                _record.FacadeWidth * 2,
                map.TileIds,
                _context.AnimationTick());
        _context.RoomView.QueueRedraw();
    }

    private void ApplyFinalRoomState(OracleRoomData room)
    {
        // drawCollapsedWingDungeon copies the six-by-six tile IDs first, then
        // rewrites room layout/collisions. UNCMP_GFXH_AGES_3c uploads only
        // w3VramTiles, so retain the original façade's attribute bytes.
        room.SetBackgroundSubtileRectangle(
            FacadeTopLeft(),
            _record.FacadeWidth * 2,
            _database.Maps[^1].TileIds,
            _context.AnimationTick());
        room.SetMetatileRectangle(
            FacadeTopLeft(),
            _record.FacadeWidth,
            _record.FinalTiles,
            _record.FinalCollisions,
            _context.AnimationTick(),
            preserveBackgroundMappings: true);
        _context.RoomView.QueueRedraw();
    }

    private void Finish()
    {
        _context.Entities.RuntimeState.SetWramByte(NativeCutsceneRequest.IndexAddress, 1);
        _context.Entities.RuntimeState.SetField("wScrollMode", 1);
        _inputControl.Cancel();
        _context.Player.EndCutsceneControl(this);
        _context.Sound.PlayRoomMusic(_record.Group, _record.Room);
        _stage = WingDungeonCollapseStage.Completed;
        _startRemoteMakuWarning();
    }

    private bool MatchesLift(BraceletTileLifted lifted) =>
        lifted.Group == _record.Group &&
        lifted.Room == _record.Room &&
        lifted.PackedPosition == _record.RockPosition &&
        lifted.SourceTile == _record.RockTile;

    private Vector2 FacadeTopLeft() => new(
        (_record.FacadePosition & 0x0f) * OracleRoomData.MetatileSize,
        (_record.FacadePosition >> 4) * OracleRoomData.MetatileSize);
}

internal enum WingDungeonCollapseStage
{
    Inactive,
    AwaitingRockLift,
    AwaitingPickup,
    PickupWait,
    PreCollapseShake,
    CollapseStart,
    InitialWait,
    FirstPhase,
    PhaseWait,
    FinalWait,
    Finish,
    Completed
}

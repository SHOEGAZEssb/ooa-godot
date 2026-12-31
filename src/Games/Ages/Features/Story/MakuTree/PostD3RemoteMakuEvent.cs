
namespace Oracles;

/// <summary>
/// Runs room 0:ba interaction $6b:$06: lightning, the temporary Ambi palace
/// scene, Black Tower explanation stage 1, and the return handoff to dynamic
/// remote Maku interaction $8a:$00/v$04.
/// </summary>
internal sealed class PostD3RemoteMakuEvent :
    RoomCutsceneCommandHost, IRoomEvent,
    IUpdatesDuringDialogueRoomEvent,
    IRoomEventDialogueContext
{
    private readonly RoomEventContext _context;
    public override RoomEventContext Context => _context;
    private readonly PostD3RemoteMakuDatabase _database = new();
    private readonly BlackTowerEntranceEventDatabase _towerDatabase = new();
    private readonly RemoteMakuThirdEssenceEvent _remoteMaku;
    private readonly NativeScriptInputControl _input;
    private readonly NativePaletteTransitionOwner _palette;
    private NativeEventScriptNpcRoomEntity? _controller;
    private CutsceneCommandRunner? _palaceScript;
    private readonly BlackTowerExplanationScroll _towerScroll;
    private int _towerScrollY;
    private PostD3RemoteMakuStage _stage;
    private int _counter;
    private int _initialFlashCounter;
    private int _towerFlashCounter;
    private NpcCharacter? _ambi;
    private NpcCharacter? _nayru;
    private BlackTowerExplanationScreen? _towerScreen;

    internal PostD3RemoteMakuEvent(
        RoomEventContext context,
        RemoteMakuThirdEssenceEvent remoteMaku)
    {
        _context = context;
        _remoteMaku = remoteMaku;
        _input = new(context.Entities.RuntimeState);
        _palette = new(context.Transitions);
        _towerScroll = new(context.Entities.RuntimeState);
    }

    public bool HasState => _stage != PostD3RemoteMakuStage.Inactive;
    public bool BlocksGameplay => HasState;
    private const byte TowerCutsceneIndex = 0x08;
    private OracleRuntimeState Memory => _context.Entities.RuntimeState;
    public bool OwnsGameLogic => _stage >= PostD3RemoteMakuStage.LoadTower &&
        Memory.ReadWramByte(NativeCutsceneRequest.IndexAddress) == TowerCutsceneIndex;
    public bool RequiresRoomEventUpdate => _stage < PostD3RemoteMakuStage.LoadTower && (_controller is null || _stage >= PostD3RemoteMakuStage.PalaceFadeIn);
    public bool SuppressesStatusBar => _stage is >= PostD3RemoteMakuStage.LoadTower and <= PostD3RemoteMakuStage.LoadReturnRoom;
    public bool DisablesLink => _stage is >= PostD3RemoteMakuStage.LoadTower and <= PostD3RemoteMakuStage.LoadReturnRoom;
    internal PostD3RemoteMakuStage Stage => _stage;
    internal int Counter => OwnsGameLogic ? TowerCounter : _counter;
    internal int TowerScrollY => _towerScrollY;
    private int TowerCounter
    {
        get => Memory.ReadWramByte(0xcbb3);
        set => Memory.SetWramByte(0xcbb3, checked((byte)value));
    }
    internal int InitialFlashCounter => _initialFlashCounter;
    internal NpcCharacter? Ambi => _ambi;
    internal NpcCharacter? Nayru => _nayru;
    internal BlackTowerExplanationScreen? TowerScreen => _towerScreen;
    internal PostD3RemoteMakuDatabase Database => _database;
    public DialogueScreenContext? DialogueScreen => _stage switch
    {
        // disableLcdAndLoadRoom clears w1Link; resetCamera clears hCameraY.
        // Gfx state $02 uses SCY=$f0 below the palace HUD.
        >= PostD3RemoteMakuStage.PalaceFadeIn and <= PostD3RemoteMakuStage.LoadTower =>
            _context.DialogueScreens.ClearedLink(0x02),
        // black Tower state 0 clears WRAM bank 1 again, writes
        // wScreenOffsetY=$70, and selects gfx state $09 (SCY=$70).
        >= PostD3RemoteMakuStage.TowerFadeIn and <= PostD3RemoteMakuStage.LoadReturnRoom =>
            _context.DialogueScreens.ClearedLink(0x09, _database.Record.ScreenOffsetY),
        _ => null
    };

    public bool Matches(int group, OracleRoomData room)
    {
        PostD3RemoteMakuRecord record = _database.Record;
        OracleSaveData save = _context.Rooms.SaveData;
        return group == record.Group && room.Id == record.Room &&
            (save.ReadWramByte(AgesWramAddress.wEssencesObtained) & record.EssenceMask) != 0 &&
            !save.HasRoomFlag(record.Group, record.Room, (byte)record.RoomFlag);
    }

    internal IRoomEntity CreatePlacedActor(OracleRoomData room, NativeObjectInstruction source) =>
        new NativeEventScriptNpcRoomEntity(NpcCharacter.CreateLogicOnly(room, source),
            _context.Entities.RuntimeState, _context.Player, () => null,
            actor => InitializePlacedActor(actor, room), AdvancePlacedActor);

    private bool InitializePlacedActor(NativeEventScriptNpcRoomEntity actor, OracleRoomData room)
    {
        // interaction6b_subid06 owns the first visit even when its guard fails.
        if (!Matches(_context.Rooms.ActiveGroup, room))
        {
            actor.Delete();
            return false;
        }
        Cancel();
        _controller = actor;
        OwnFade();
        _input.SetDisabledObjects(1);
        _input.SetMenuDisabled(1);
        _counter = _database.Record.InitialWait;
        actor.WriteByte(0x46, _counter);
        _stage = PostD3RemoteMakuStage.InitialWait;
        return false; // state 0 installs counter1; the next visit decrements it.
    }

    private void AdvancePlacedActor(NativeEventScriptNpcRoomEntity actor)
    {
        if (!ReferenceEquals(actor, _controller)) return;
        AdvanceStage();
        _palette.Advance();
        if (actor.Finished) return; // disableLcdAndLoadRoom retires the source slot.
        actor.WriteByte(0x46, _counter);
        actor.WriteByte(0x45, _stage switch
        {
            PostD3RemoteMakuStage.InitialWait => 0,
            PostD3RemoteMakuStage.InitialFlash => 1,
            _ => 2
        });
    }

    public void UpdateFrame()
    {
        // the first global cutscene update follows the physical interaction's
        // room-load visit; do not dispatch the new palace phase twice.
        if (_controller is not null)
        {
            _controller = null;
            return;
        }
        if (OwnsGameLogic) return;
        AdvanceStage();
        _palette.Advance();
    }

    // CUTSCENE_BLACK_TOWER_EXPLANATION dispatches its native state before
    // updateAllObjects, with the palette thread visited at the completed tail.
    internal void AdvanceBeforeObjects()
    {
        if (!OwnsGameLogic) return;
        AdvanceStage();
        if (OwnsGameLogic) Memory.SetField("wCutsceneState", (byte)(_stage switch
        {
            PostD3RemoteMakuStage.LoadTower => 0,
            PostD3RemoteMakuStage.TowerFadeIn or PostD3RemoteMakuStage.TowerWait => 1,
            PostD3RemoteMakuStage.TowerDialogue => 2,
            PostD3RemoteMakuStage.TowerPostWait => 3,
            PostD3RemoteMakuStage.TowerScrolling => 4,
            PostD3RemoteMakuStage.TowerHold => 5,
            PostD3RemoteMakuStage.TowerFadeOut or PostD3RemoteMakuStage.LoadReturnRoom => 6,
            _ => 7
        }));
    }

    internal void AdvanceAfterObjects()
    {
        if (OwnsGameLogic) _palette.Advance();
    }

    private void AdvanceStage()
    {
        switch (_stage)
        {
            case PostD3RemoteMakuStage.Inactive:
                return;
            case PostD3RemoteMakuStage.InitialWait:
                if (--_counter == 0)
                {
                    _context.Sound.PlaySound(SoundId.SndLightning);
                    _initialFlashCounter = 1;
                    _stage = PostD3RemoteMakuStage.InitialFlash;
                }
                return;
            case PostD3RemoteMakuStage.InitialFlash:
                UpdateInitialFlash();
                return;
            case PostD3RemoteMakuStage.PreludeFadeOut:
                // interaction6b_subid06 observes the completed palette
                // thread on its own physical visit and replaces the room.
                if (!_context.Transitions.NativePaletteFadeActive) LoadPalace();
                return;
            case PostD3RemoteMakuStage.PalaceFadeIn:
            case PostD3RemoteMakuStage.PalaceWait:
            case PostD3RemoteMakuStage.PalaceDialogue:
            case PostD3RemoteMakuStage.PalacePostWait:
            case PostD3RemoteMakuStage.PalaceFadeOut:
                return; // Ambi's physical slot runs the imported script.
            case PostD3RemoteMakuStage.LoadTower:
                LoadTower();
                return;
            case PostD3RemoteMakuStage.TowerFadeIn:
                UpdateTowerEffects();
                if (_context.Transitions.NativePaletteFadeActive) return;
                _stage = PostD3RemoteMakuStage.TowerWait;
                AdvanceTowerIntroWait();
                return;
            case PostD3RemoteMakuStage.TowerWait:
                UpdateTowerEffects();
                AdvanceTowerIntroWait();
                return;
            case PostD3RemoteMakuStage.TowerDialogue:
                UpdateTowerEffects();
                if (!_context.DialogueOpen)
                {
                    TowerCounter = _database.Record.ExplanationPostWait;
                    _stage = PostD3RemoteMakuStage.TowerPostWait;
                }
                return;
            case PostD3RemoteMakuStage.TowerPostWait:
                UpdateTowerEffects();
                if (--TowerCounter == 0)
                {
                    _towerScroll.Begin(1);
                    _stage = PostD3RemoteMakuStage.TowerScrolling;
                }
                return;
            case PostD3RemoteMakuStage.TowerScrolling:
                UpdateTowerEffects();
                int previousScrollY = _towerScrollY;
                if (_towerScroll.Advance(ref _towerScrollY))
                {
                    TowerCounter = BlackTowerExplanationScroll.HoldUpdates;
                    _stage = PostD3RemoteMakuStage.TowerHold;
                    // Shared state2 falls through func_6733 on the last
                    // scroll visit, running the lightning helper again.
                    UpdateTowerEffects();
                    AdvanceTowerHold();
                }
                else if (previousScrollY != _towerScrollY)
                    _towerScreen!.SetTowerScroll(_towerScrollY);
                return;
            case PostD3RemoteMakuStage.TowerHold:
                UpdateTowerEffects();
                AdvanceTowerHold();
                return;
            case PostD3RemoteMakuStage.TowerFadeOut:
                // State6 renders OAM but does not call func_6ef7.
                if (!_context.Transitions.NativePaletteFadeActive) LoadReturnRoom();
                return;
            case PostD3RemoteMakuStage.LoadReturnRoom:
                LoadReturnRoom();
                return;
            case PostD3RemoteMakuStage.ReturnFadeIn:
                if (!_context.Transitions.NativePaletteFadeActive)
                    FinishReturn();
                return;
            default:
                throw new InvalidOperationException(
                    $"Unsupported post-D3 stage {_stage}.");
        }
    }

    public void UpdateDuringDialogueFrame()
    {
        // The global tower handler runs before objects even during text.
    }

    public void Cancel()
    {
        bool controlled = HasState;
        if (_controller is { Finished: false } controller && GodotObject.IsInstanceValid(controller.Npc))
            controller.Delete();
        _controller = null;
        _palaceScript?.Clear();
        _palaceScript = null;
        _input.Cancel();
        _palette.Cancel();
        if (OwnsGameLogic) Memory.SetWramByte(NativeCutsceneRequest.IndexAddress, 1);
        if (controlled && Memory.ReadField("wCutsceneTrigger") == TowerCutsceneIndex) Memory.SetField("wCutsceneTrigger", 0);
        RemoveTowerScreen();
        if (GodotObject.IsInstanceValid(_ambi)) _ambi!.SetActive(false);
        if (GodotObject.IsInstanceValid(_nayru)) _nayru!.SetActive(false);
        _ambi = null;
        _nayru = null;
        _context.Hud.Visible = true;
        if (controlled) _context.Transitions.NativeRoomUsesFullScreen = false;
        RestoreFade();
        if (controlled)
        {
            // Cancellation releases this owner, not a retired Link slot.
            // A subsequent room load owns the new object allocation.
            _context.Player.Visible = _context.Player.NativeObjectSlotAllocated;
            _context.Player.EndCutsceneControl(this);
        }
        _stage = PostD3RemoteMakuStage.Inactive;
        _counter = 0;
        _initialFlashCounter = 0;
        _towerFlashCounter = 0;
        _context.Player.EndCutsceneControl(this);
    }

    private void UpdateInitialFlash()
    {
        bool white = _initialFlashCounter is 1 or 2 or 5 or 6 or 9 or 10;
        SetWhiteFade(white ? 1.0f : 0.0f);
        _initialFlashCounter++;
        if (_initialFlashCounter <= _database.Record.FlashFrames)
            return;
        _initialFlashCounter = 0;
        SetWhiteFade(0.0f);
        _palette.WhiteFade(true);
        _stage = PostD3RemoteMakuStage.PreludeFadeOut;
    }

    private void LoadPalace()
    {
        PostD3RemoteMakuRecord record = _database.Record;
        // disableLcdAndLoadRoom retires the complete old bank-one set,
        // including w1Link, before parsing the two source placements.
        _context.Entities.ClearFullscreenCutsceneObjects(_context.Rooms, _context.Player);
        OracleRoomData loaded = _context.Rooms.LoadCutsceneRoom(
            record.PalaceGroup, record.PalaceRoom);
        _context.RoomView.SetRoom(loaded);
        _context.Entities.LoadCutsceneRoom(
            record.PalaceGroup, loaded, includeTimePortals: false);
        _context.Player.BeginCutsceneControl(owner: this);
        _context.Transitions.ResetCamera();
        _context.Player.Visible = false;

        _ambi = AllocatePalaceActor(_database.CreateAmbiRecord());
        _nayru = AllocatePalaceActor(_database.CreateNayruRecord());
        _context.Sound.PlaySound(record.Music);
        _palette.WhiteFade(false, advanceDuringGraphicsTransfer: true);
        _stage = PostD3RemoteMakuStage.PalaceFadeIn;
    }

    private NpcCharacter AllocatePalaceActor(NpcRecord record)
    {
        var entity = _context.Entities.TryAllocateInteraction(() =>
        {
            var npc = NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot);
            var native = new NativeEventScriptNpcRoomEntity(npc, _context.Entities.RuntimeState,
                _context.Player, () => InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot).Get(record.Id, record.SubId),
                InitializePalaceActor, AdvancePalaceActor);
            native.InitializationGraphicsOnlyOnRoomArrival = false;
            return native;
        }) ?? throw new InvalidOperationException("Post-D3 palace source interaction allocation failed.");
        return entity.Npc;
    }

    private bool InitializePalaceActor(NativeEventScriptNpcRoomEntity actor)
    {
        actor.Npc.SetScriptAnimation(actor.Npc.Record.DownAnimation);
        actor.Npc.SetAnimationRate(0);
        actor.Npc.SetFixedDrawPriority(ObjectDrawPriority.BehindLinkZIndex, withTerrainEffects: true);
        actor.Npc.SetScriptVisible(true);
        if (actor.Npc.Record.Id == _database.Record.NayruId)
        {
            actor.WriteByte(0x5c, 6);
            actor.Npc.SetScriptPaletteOverride(_database.PossessedNayruPalette);
        }
        else
        {
            _palaceScript = new CutsceneCommandRunner(this, actor.Npc.NativeState);
            _palaceScript.Start(_database.PalaceCommands);
        }
        return false;
    }

    private void AdvancePalaceActor(NativeEventScriptNpcRoomEntity actor)
    {
        actor.Npc.AdvanceAnimationUpdates(1); // ambi_updateAnimationAndRunScript
        if (actor.Npc.Record.Id != _database.Record.AmbiId || _palaceScript is null) return;
        if (_stage == PostD3RemoteMakuStage.PalaceDialogue && !_context.DialogueOpen)
            _stage = PostD3RemoteMakuStage.PalacePostWait;
        _palaceScript.AdvanceFrame();
        if (!_palaceScript.Active) actor.Delete();
    }

    public override bool GateOpen(string gate)
    {
        if (gate != "PaletteDone") throw UnsupportedCommand(gate);
        if (_context.Transitions.NativePaletteFadeActive) return false;
        if (_stage == PostD3RemoteMakuStage.PalaceFadeIn) _stage = PostD3RemoteMakuStage.PalaceWait;
        return true;
    }

    public override void ShowText(int id, string message)
    {
        _context.ShowDialogue(message, sourceTextId: id);
        _stage = PostD3RemoteMakuStage.PalaceDialogue;
    }

    public override void RunNativeHandler(string handler)
    {
        if (handler != "FadeOutWhite") throw UnsupportedCommand(handler);
        _palette.WhiteFade(true, advanceDuringGraphicsTransfer: true);
        _stage = PostD3RemoteMakuStage.PalaceFadeOut;
    }

    public override void ScriptEnded()
    {
        _stage = PostD3RemoteMakuStage.LoadTower;
        // interactionCode4d selects the next foreground handler after this
        // object pass. The ordinary main-thread request owns selection.
        Memory.SetField("wCutsceneTrigger", TowerCutsceneIndex);
    }

    private void LoadTower()
    {
        // State 0 disables the LCD and clears bank 1 and screen variables,
        // including the retired Link position and the palace actors.
        _context.Entities.ClearFullscreenCutsceneObjects(_context.Rooms, _context.Player);
        _ambi = null;
        _nayru = null;
        _towerScreen = new BlackTowerExplanationScreen(_towerDatabase, stage: 1)
        {
            Name = "PostD3BlackTowerExplanationScreen"
        };
        _context.InterfaceLayer.AddChild(_towerScreen);
        _context.Hud.HideStatusBar();
        _context.Hud.Visible = false;
        _context.Transitions.NativeRoomUsesFullScreen = true;
        _towerScrollY = _database.Record.ScreenOffsetY;
        _towerFlashCounter = 0;
        TowerCounter = _database.Record.ExplanationWait;
        Memory.SetField("wScreenOffsetY", (byte)_towerScrollY);
        SetWhiteFade(1.0f);
        _palette.WhiteFade(false, advanceDuringGraphicsTransfer: true);
        _stage = PostD3RemoteMakuStage.TowerFadeIn;
    }

    private void AdvanceTowerIntroWait()
    {
        if (--TowerCounter != 0) return;
        _context.ShowDialogue(_database.Record.ExplanationText,
            textboxFlags: _database.Record.ExplanationTextboxFlags,
            sourceTextId: _database.Record.ExplanationTextId);
        _stage = PostD3RemoteMakuStage.TowerDialogue;
    }

    private void AdvanceTowerHold()
    {
        if (--TowerCounter != 0) return;
        _palette.WhiteFade(true);
        _stage = PostD3RemoteMakuStage.TowerFadeOut;
    }

    private void UpdateTowerEffects()
    {
        if (_towerFlashCounter != 0)
        {
            bool white = _towerFlashCounter is 1 or 2 or 5 or 6 or 9 or 10;
            _towerScreen!.SetFlashWhite(white);
            _towerFlashCounter++;
            if (_towerFlashCounter > _database.Record.FlashFrames)
            {
                _towerFlashCounter = 0;
                _towerScreen.SetFlashWhite(false);
            }
            return;
        }
        if ((_context.Entities.FrameCounter & 0x1f) != 0 ||
            (_context.Entities.NextRandomValue() & 0x07) != 0)
        {
            return;
        }
        _towerFlashCounter = 1;
        _context.Sound.PlaySound(SoundId.SndLightning);
    }

    private void LoadReturnRoom()
    {
        PostD3RemoteMakuRecord record = _database.Record;
        RemoveTowerScreen();
        _context.Transitions.NativeRoomUsesFullScreen = false;
        OracleRoomData loaded = _context.Rooms.LoadCutsceneRoom(
            record.Group, record.Room);
        _context.RoomView.SetRoom(loaded);
        _context.Entities.LoadCutsceneRoom(
            record.Group, loaded, includeTimePortals: false);
        _context.Transitions.ResetCamera();
        _context.Player.WarpTo(
            new Vector2(record.ReturnX, record.ReturnY), recordSafe: false);
        // blackTowerExplanationCutsceneHandler state6 calls
        // disableLcdAndLoadRoom_body, clearing the whole physical bank-one
        // page before allocating Link at $65,$58. This is a new D0 object,
        // not an ordinary convenience reposition of the previous body.
        _context.Player.ClearNativeLinkRegistersForRoomLoad();
        // State6 restores a normal physical Link while the global fade
        // still owns control. Do not retain the palace's absent-body owner.
        _context.Player.BeginCutsceneControl(interruptBracelet:false, owner:this, retainsNativeNormalDispatch:true);
        _context.Player.Face(record.ReturnDirection switch
        {
            0 => Vector2I.Up,
            1 => Vector2I.Right,
            2 => Vector2I.Down,
            3 => Vector2I.Left,
            _ => throw new InvalidOperationException(
                $"Unsupported Link direction ${record.ReturnDirection:x2}.")
        });
        _context.Sound.PlaySound(SoundId.SndCtrlStopMusic);
        _context.Hud.ShowStatusBar();
        _context.Hud.Visible = true;
        if (!_remoteMaku.AllocateAfterPostD3(
                record.PastFlagGroup,
                record.PastFlagRoom,
                record.PastRoomFlag,
                record.StandardGlobalFlag))
        {
            throw new InvalidOperationException(
                "Dynamic remote Maku $8a:$00/v$04 could not initialize in " +
                "room 0:ba after the post-D3 return.");
        }
        // The global handler runs before the shared object pass; Link's
        // allocated state zero is dispatched normally later in this update.
        SetWhiteFade(1.0f);
        _palette.WhiteFade(false, advanceDuringGraphicsTransfer: true);
        _stage = PostD3RemoteMakuStage.ReturnFadeIn;
    }

    private void FinishReturn()
    {
        RestoreFade();
        _stage = PostD3RemoteMakuStage.Inactive;
        Memory.SetWramByte(NativeCutsceneRequest.IndexAddress, 1);
        _context.Player.EndCutsceneControl(this);
        // Native state 7 writes these masks before updateAllObjects.
        _input.SetDisabledObjects(1);
        _input.SetMenuDisabled(1);
        _input.Relinquish();
        // The global handler now runs before updateAllObjects; the normal
        // interaction tail drives the successor in this same update.
    }

    private void OwnFade()
    {
        if (EventResources.CaptureFullScreenFade(_context.Hud.ZIndex + 1))
            SetWhiteFade(0.0f);
    }

    private void RestoreFade()
    {
        SetWhiteFade(0.0f);
        EventResources.ReleaseFullScreenFade(restoreColor: false);
    }

    private void RemoveTowerScreen()
    {
        if (_towerScreen is null)
            return;
        if (_towerScreen.GetParent() == _context.InterfaceLayer)
            _context.InterfaceLayer.RemoveChild(_towerScreen);
        _towerScreen.QueueFree();
        _towerScreen = null;
    }

    private void SetWhiteFade(float alpha) =>
        _context.Fade.Color = new Color(
            1, 1, 1, Mathf.Clamp(alpha, 0.0f, 1.0f));
}

internal enum PostD3RemoteMakuStage
{
    Inactive,
    InitialWait,
    InitialFlash,
    PreludeFadeOut,
    PalaceFadeIn,
    PalaceWait,
    PalaceDialogue,
    PalacePostWait,
    PalaceFadeOut,
    LoadTower,
    TowerFadeIn,
    TowerWait,
    TowerDialogue,
    TowerPostWait,
    TowerScrolling,
    TowerHold,
    TowerFadeOut,
    LoadReturnRoom,
    ReturnFadeIn
}

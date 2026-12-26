
namespace Oracles;

/// <summary>
/// Room 3:ae's INTERAC_HARP_OF_AGES_SPAWNER $b3:$00 and the $36:$07
/// post-pickup Nayru vision. The wrapper states remain native while
/// nayruScript07 runs through the typed command runner.
/// </summary>
internal sealed class HarpOfAgesEvent :
    RoomCutsceneCommandHost,
    IRoomEntryEvent,
    ICutsceneCommandHost,
    IUpdatesDuringDialogueRoomEvent
{
    private readonly RoomEventContext _context;
    private readonly HarpOfAgesEventDatabase _database = RoomEventSourceData.Shared.HarpOfAges;
    private CutsceneCommandRunner _runner;
    private readonly NativeScriptInputControl _spawnerInput;
    private readonly NativePaletteTransitionOwner _palette;
    private NativeEventScriptNpcRoomEntity? _visionActor;
    private OracleRoomData? _fadeSourceRoom;
    private Color[,]? _fadeBackground;
    private IReadOnlyDictionary<int, Color[]>? _fadeSprites;
    private PlayHarpSongRoomEntity? _song;
    private readonly List<FloatingMusicNoteRoomEntity> _notes = new();
    private HarpOfAgesEventStage _stage;
    private GroundTreasurePickup? _harp;
    private GroundTreasurePickup? _echoReward;
    private NpcCharacter? _sparkle;
    private NpcCharacter? _nayru;
    private int _stageCounter;
    private int _textboxFlags;
    private int _noteSerial;
    private int _songNotesRetired;

    internal HarpOfAgesEvent(RoomEventContext context)
    {
        _context = context;
        _runner = new CutsceneCommandRunner(this);
        _spawnerInput = new(context.Entities.RuntimeState);
        _palette = new(context.Transitions);
        _context.Entities.GroundTreasureCollected += OnGroundTreasureCollected;
    }

    public bool HasState => _stage != HarpOfAgesEventStage.Inactive;
    public bool BlocksGameplay => _stage is
        HarpOfAgesEventStage.AwaitingTextOpen or
        HarpOfAgesEventStage.AwaitingTextClose or
        HarpOfAgesEventStage.FadeOut or
        HarpOfAgesEventStage.BlackHold or
        HarpOfAgesEventStage.NayruFlicker or
        HarpOfAgesEventStage.Script;

    internal HarpOfAgesEventStage Stage => _stage;
    internal GroundTreasurePickup? Harp => _harp;
    internal GroundTreasurePickup? EchoReward => _echoReward;
    internal NpcCharacter? Sparkle => _sparkle;
    internal NpcCharacter? Nayru => _nayru;
    internal int StageCounter => _stageCounter;
    internal int CommandInstruction => _runner.Instruction;
    internal int CommandCounter => _runner.Counter;
    internal int TextboxFlags => _textboxFlags;
    internal int MusicNoteCount => _notes.Count;
    internal int MusicNotesSpawned => _noteSerial + _songNotesRetired + (_song?.NotesSpawned ?? 0);
    internal HarpOfAgesEventDatabase Database => _database;

    public bool Matches(int group, OracleRoomData room)
    {
        HarpOfAgesEventRecord record = _database.Record;
        return group == record.Group &&
            room.Id == record.Room &&
            !_context.Rooms.SaveData.HasRoomFlag(
                record.Group, record.Room, (byte)record.RoomFlag);
    }

    public void Start(OracleRoomData _) => Cancel();

    internal IRoomEntity CreateSpawner(OracleRoomData room, NativeObjectInstruction source) =>
        new HarpOfAgesSpawnerRoomEntity(_context, room, source, this);

    internal bool TryInitializePlacedSpawner()
    {
        _context.Entities.RuntimeState.SetField("wTmpcfc0", 0);
        if (!_context.Entities.InteractionSlotAvailable) return false;
        HarpOfAgesEventRecord record = _database.Record;
        TreasureObjectRecord treasure =
            _context.Treasures.GetObject(record.HarpObject);
        if (treasure.TreasureId != record.HarpTreasure ||
            treasure.SubId != 0 || treasure.Parameter != 0)
        {
            throw UnsupportedCommand(
                $"{record.HarpObject} no longer represents " +
                $"treasure ${record.HarpTreasure:x2}:$00");
        }
        TreasureObjectVisualRecord visual =
            _context.Treasures.GetObjectVisual(treasure.Graphic);
        var pickupRecord = new GroundTreasureDatabaseRecord(
            record.Group,
            record.Room,
            0,
            record.HarpY,
            record.HarpX,
            treasure.Name,
            visual.Sprite,
            visual.TileBase,
            visual.Palette,
            visual.Animation,
            treasure.TextId,
            treasure.Message,
            "harpOfAgesSpawner.s:@state0",
            SpawnMode: TreasureSpawnMode.Instant,
            GrabMode: TreasureGrabMode.TwoHands,
            SourceGrayscaleInverted: visual.SourceGrayscaleInverted);
        var parent = _context.Entities.TryCreateInteractionEntity(new GroundTreasureSpawn(pickupRecord));
        if (parent?.PresentationNode is not GroundTreasurePickup harp) return false;
        _harp = harp;

        HarpOfAgesVisualRecord sparkle = _database.Visual("Sparkle");
        var attached = _context.Entities.TryAllocateInteraction(() =>
        {
            var actor = NpcCharacter.CreateFromRecord(sparkle.ToNpcRecord(record.Group, record.Room, 0, 0, animation: 0),
                AgesGameContent.AssetRoot);
            actor.Name = "HarpOfAgesSparkle";
            actor.SetGraphicsSourceOffset(sparkle.SourceOffset);
            actor.SetScriptAnimation(sparkle.Animation0);
            return new AttachedInteractionSparkleRoomEntity(actor, _context.Entities, _context.Player, parent!);
        });
        _sparkle = attached?.Npc;
        _stage = HarpOfAgesEventStage.AwaitingPickup;
        return true;
    }

    internal bool AdvancePlacedSpawner()
    {
        switch (_stage)
        {
            case HarpOfAgesEventStage.AwaitingPickup:
            case HarpOfAgesEventStage.PickupDelay:
                if (_context.Rooms.SaveData.HasRoomFlag(_database.Record.Group, _database.Record.Room,
                    (byte)_database.Record.RoomFlag))
                {
                    BeginPickupCutscene();
                    // The native state1 handler falls through directly into
                    // state2 when the treasure text was already open.
                    if (_context.DialogueOpen)
                    {
                        _context.Player.Face(Vector2I.Up);
                        _stage = HarpOfAgesEventStage.AwaitingTextClose;
                    }
                }
                return true;
            case HarpOfAgesEventStage.AwaitingTextOpen:
                if (_context.DialogueOpen)
                {
                    _context.Player.Face(Vector2I.Up);
                    _stage = HarpOfAgesEventStage.AwaitingTextClose;
                }
                return true;
            case HarpOfAgesEventStage.AwaitingTextClose:
                if (!_context.DialogueOpen) BeginFadeOut();
                return true;
            case HarpOfAgesEventStage.FadeOut:
                UpdateFadeOut();
                return true;
            case HarpOfAgesEventStage.BlackHold:
                if (_stageCounter > 0) _stageCounter--;
                if (_stageCounter != 0) return true;
                if (!_context.Entities.InteractionSlotAvailable) { _stageCounter = 1; return true; }
                SpawnNayru();
                return false;
            default:
                return false;
        }
    }

    public void UpdateFrame()
    {
        if (!HasState)
            return;

        UpdateMusicNotes();

        switch (_stage)
        {
            case HarpOfAgesEventStage.AwaitingPickup:
            case HarpOfAgesEventStage.PickupDelay:
            case HarpOfAgesEventStage.AwaitingTextOpen:
            case HarpOfAgesEventStage.AwaitingTextClose:
            case HarpOfAgesEventStage.FadeOut:
            case HarpOfAgesEventStage.BlackHold:
                return; // the physical $b3 interaction owns these visits

            case HarpOfAgesEventStage.NayruFlicker:
            case HarpOfAgesEventStage.Script:
                return; // the physical $36:$07 interaction owns these visits

            case HarpOfAgesEventStage.FadeInTail:
                UpdateFadeInTail();
                return;

            default:
                throw UnsupportedCommand($"update stage {_stage}");
        }
    }

    public void UpdateDuringDialogueFrame() => UpdateFrame();

    // The independent palette lane runs after the main object pass, even
    // when the $b3/$36 source actor is waiting on its completion.
    internal void AdvanceAfterObjects() => _palette.Advance();

    public void Cancel()
    {
        _runner.Clear();
        _spawnerInput.Cancel();
        if (_song is { Finished: false }) _song.ReleaseNativeInteractionSlot();
        _song = null;
        _visionActor = null;
        _context.Player.EndHarpPose();
        _context.Player.EndCutsceneControl(this);
        _context.Hud.ShowStatusBar();
        _context.RoomView.ClearBackgroundFade();
        RestoreFadePresentation();
        if (GodotObject.IsInstanceValid(_sparkle)) _sparkle!.SetActive(false);
        if (GodotObject.IsInstanceValid(_nayru)) _nayru!.SetActive(false);
        foreach (var note in _notes)
        {
            if (note.Finished) continue;
            note.ReleaseNativeInteractionSlot();
            if (note.Node is NpcCharacter actor && GodotObject.IsInstanceValid(actor)) actor.SetActive(false);
        }
        _notes.Clear();
        _harp = null;
        _echoReward = null;
        _sparkle = null;
        _nayru = null;
        _stageCounter = 0;
        _textboxFlags = 0;
        _noteSerial = 0;
        _songNotesRetired = 0;
        _stage = HarpOfAgesEventStage.Inactive;
        _context.Player.EndCutsceneControl(this);
    }

    private void OnGroundTreasureCollected(
        GroundTreasurePickup treasure,
        Player _)
    {
        if (_stage == HarpOfAgesEventStage.AwaitingPickup &&
            ReferenceEquals(treasure, _harp))
        {
            _stage = HarpOfAgesEventStage.PickupDelay;
        }
    }

    private void BeginPickupCutscene()
    {
        HarpOfAgesEventRecord record = _database.Record;
        if (!_context.Rooms.SaveData.HasRoomFlag(
            record.Group, record.Room, (byte)record.RoomFlag))
        {
            throw UnsupportedCommand(
                "begin the pickup cutscene before ROOMFLAG_ITEM was set");
        }
        _context.Sound.PlaySound(SoundId.SndCtrlStopMusic);
        _spawnerInput.SetDisabledObjects(0x80);
        _spawnerInput.SetMenuDisabled(0x80);
        _stage = HarpOfAgesEventStage.AwaitingTextOpen;
    }

    private void BeginFadeOut()
    {
        _context.Entities.RuntimeState.SetField("wTmpcfc0",
            (byte)(_context.Entities.RuntimeState.ReadField("wTmpcfc0") | 1));
        _stageCounter = 0;
        _fadeSourceRoom = _context.Rooms.CurrentRoom;
        _fadeBackground = _context.Rooms.BackgroundPalettes.Capture();
        _fadeSprites = Enumerable.Range(0, 8).ToDictionary(index => index,
            index => _context.Entities.NativeObjectPalettes?.TryGetValue(index, out var palette) == true
                ? (Color[])palette.Clone() : OracleOamCompositor.GetStandardSpritePalette(index));
        _context.Hud.HideStatusBar();
        // Native fadeoutToBlackWithDelay(2) excludes sprite palette zero.
        _palette.MaskedFade(Colors.Black, true, 0xff, 0xfe,
            _fadeBackground, _fadeSprites, _database.Record.FadeDelay);
        _stage = HarpOfAgesEventStage.FadeOut;
    }

    private void UpdateFadeOut()
    {
        _stageCounter++;
        if (_context.Transitions.NativePaletteFadeActive) return;
        // $b3 state4 consumes the first decrement on the same visit that
        // observes wPaletteThread_mode=0.
        _stageCounter = _database.Record.BlackHold - 1;
        _stage = HarpOfAgesEventStage.BlackHold;
    }

    private void SpawnNayru()
    {
        HarpOfAgesEventRecord record = _database.Record;
        var visual = _database.Visual("Nayru");
        _visionActor = _context.Entities.TryAllocateInteraction(() =>
        {
            var actor = NpcCharacter.CreateFromRecord(visual.ToNpcRecord(record.Group, record.Room,
                record.SpawnerY, record.SpawnerX, animation: 2), AgesGameContent.AssetRoot);
            actor.Name = "HarpOfAgesNayru";
            actor.AppendScriptGraphics(visual.ExtraSprite);
            actor.SetScriptAnimation(visual.Animation(2));
            actor.SetAnimationRate(0.0f);
            var native = new NativeEventScriptNpcRoomEntity(actor, _context.Entities.RuntimeState, _context.Player,
                () => InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot).Get(AgesInteractionId.Nayru, 7),
                InitializeNayruVision, AdvanceNayruVision);
            native.InitializationGraphicsOnlyOnRoomArrival = false;
            return native;
        }) ?? throw new InvalidOperationException("The checked Harp vision interaction allocation unexpectedly failed.");
        _nayru = _visionActor.Npc;
    }

    private bool InitializeNayruVision(NativeEventScriptNpcRoomEntity actor)
    {
        _stageCounter = _database.Record.NayruFlicker;
        actor.WriteByte(0x46, _stageCounter);
        actor.WriteByte(0x40, 0x81);
        actor.Npc.SetExplicitDrawPriority(ObjectDrawPriority.BehindLinkZIndex, withTerrainEffects: true);
        actor.Npc.SetScriptVisible(true);
        var memory = _context.Entities.RuntimeState;
        memory.SetField("wInteractionIDToLoadExtraGfx", AgesInteractionId.Nayru);
        memory.SetWramByte(AgesWramAddress.wLoadedTreeGfxIndex, AgesInteractionId.Nayru);
        _stage = HarpOfAgesEventStage.NayruFlicker;
        return false;
    }

    private void AdvanceNayruVision(NativeEventScriptNpcRoomEntity actor)
    {
        if (_stage == HarpOfAgesEventStage.NayruFlicker)
        {
            actor.WriteByte(0x46, --_stageCounter);
            if (_stageCounter != 0)
            {
                actor.Npc.SetScriptVisible(!actor.Npc.Visible);
                return;
            }

            _context.Entities.RuntimeState.SetField("wTmpcfc0", 0);
            actor.WriteByte(0x45, 1);
            actor.Npc.SetExplicitDrawPriority(ObjectDrawPriority.BehindLinkZIndex);
            actor.Npc.SetScriptVisible(true);
                _context.Sound.PlaySound(_database.Record.NayruMusic);
            _runner = new(this, actor.Npc.NativeState!);
            _runner.Start(_database.Commands);
            _stage = HarpOfAgesEventStage.Script;
            return;
        }
        if (_stage != HarpOfAgesEventStage.Script) { actor.Delete(); return; }
        _runner.AdvanceFrame();
        if (_stage != HarpOfAgesEventStage.Script) { actor.Delete(); return; }
        if ((_context.Entities.RuntimeState.ReadField("wTmpcfc0") & 1) != 0) return;
        if (actor.ReadByte(0x48) == 7)
        {
            int parameter = actor.Npc.ConsumeAnimationParameter();
            if (parameter != 0)
                SpawnMusicNote(actor.Npc.Position + new Vector2(parameter == 1 ? -6 : 8, -4), parameter == 1);
        }
        actor.Npc.AdvanceAnimationUpdates(1);
    }

    private void SpawnMusicNote(Vector2 position, bool floatsLeft)
    {
        if (FloatingMusicNoteRoomEntity.Spawn(_context.Entities, position, floatsLeft, $"HarpMusicNote{_noteSerial}") is not { } note)
            return;
        _notes.Add(note);
        _noteSerial++;
    }

    private void UpdateMusicNotes() => _notes.RemoveAll(note => note.Finished);

    private bool UpdatePlayHarpSong(int commandUpdate, int frames)
    {
        if (frames != _database.Record.SongNativeFrames) throw UnsupportedCommand("unexpected harp song source length");
        if (_song is null)
        {
            _song = _context.Entities.TryAllocateInteraction(() =>
                new PlayHarpSongRoomEntity(_context, 0, _database.Record));
            return false;
        }
        if ((_context.Entities.RuntimeState.ReadField("wTmpcfc0") & 0x80) == 0) return false;
        _songNotesRetired += _song.NotesSpawned;
        _song = null;
        return true;
    }

    private void BeginFadeInTail()
    {
        _spawnerInput.SetDisabledObjects(0);
        _spawnerInput.SetMenuDisabled(0);
        _context.Player.EndHarpPose();
        _context.Player.EndCutsceneControl(this);
        _context.Sound.PlayRoomMusic(_database.Record.Group, _database.Record.Room);
        _context.Hud.ShowStatusBar();
        if (_fadeBackground is null || _fadeSprites is null) throw UnsupportedCommand("missing source palettes for Harp return fade");
        _palette.MaskedFade(Colors.White, false, 0xff, 0xff,
            _fadeBackground, _fadeSprites, _database.Record.FinalFadeDelay);
        _stageCounter = 0;
        _stage = HarpOfAgesEventStage.FadeInTail;
    }

    private void UpdateFadeInTail()
    {
        _stageCounter++;
        if (_context.Transitions.NativePaletteFadeActive) return;
        RestoreFadePresentation();
        _stage = HarpOfAgesEventStage.Inactive;
    }

    private void RestoreFadePresentation()
    {
        if (ReferenceEquals(_fadeSourceRoom, _context.Rooms.CurrentRoom) && _fadeBackground is not null)
        {
            _palette.Cancel();
            _context.Rooms.BackgroundPalettes.Restore(_fadeBackground);
            if (_fadeSprites is not null) _context.Entities.SetNativeObjectPalette(_fadeSprites);
        }
        _palette.Relinquish();
        _fadeSourceRoom = null;
        _fadeBackground = null;
        _fadeSprites = null;
    }

    public override RoomEventContext Context => _context;

    bool ICutsceneCommandHost.HasActorBinding(CutsceneActorId actor) =>
        actor.Value == "Nayru";

    void ICutsceneCommandHost.ShowText(int textId, string message)
    {
        if (textId is not (0x1d10 or 0x1d11))
            throw UnsupportedCommand($"show text TX_{textId:x4}");
        _context.ShowDialogue(message, textboxFlags: _textboxFlags);
    }

    void ICutsceneCommandHost.SetActorAnimation(
        string actor,
        int animation,
        string encodedAnimation)
    {
        if (actor != "Nayru" || _nayru is null ||
            encodedAnimation != _database.Visual("Nayru").Animation(animation))
        {
            throw UnsupportedCommand(
                $"set actor '{actor}' animation ${animation:x2}");
        }
        _nayru.SetScriptAnimation(encodedAnimation);
        _nayru.SetAnimationRate(0.0f);
    }

    void ICutsceneCommandHost.WriteObjectByte(
        string actor,
        int address,
        int value)
    {
        if (actor != "Nayru" || address != 0x08 ||
            value is not (0x02 or 0x07))
        {
            throw UnsupportedCommand(
                $"write actor '{actor}' byte ${address:x2}=${value:x2}");
        }
        if (_visionActor is { Finished: false }) _visionActor.WriteByte(0x48, value);
    }

    void ICutsceneCommandHost.WriteMemory(string binding, int value)
    {
        if (binding != "TextboxFlags" ||
            value != _database.Record.TextboxFlags)
        {
            throw UnsupportedCommand($"write '{binding}'=${value:x2}");
        }
        _textboxFlags = value;
    }

    protected override int ScriptRewardTextboxFlags => _textboxFlags;
    protected override void OnScriptTreasureSpawned(GroundTreasurePickup treasure) => _echoReward = treasure;

    void ICutsceneCommandHost.RunNativeHandler(string handler)
    {
        if (handler != "ToggleNayruAnimation")
            throw UnsupportedCommand($"run native handler '{handler}'");
        var memory = _context.Entities.RuntimeState;
        memory.SetField("wTmpcfc0", (byte)(memory.ReadField("wTmpcfc0") ^ 1));
    }

    bool ICutsceneCommandHost.UpdateNativeHandler(
        string handler,
        CutsceneActorId? actor,
        int commandUpdate,
        int frames,
        string payload)
    {
        if (handler != "PlayHarpSong" ||
            actor is not null ||
            !string.IsNullOrEmpty(payload))
        {
            throw UnsupportedCommand($"update native handler '{handler}'");
        }
        return UpdatePlayHarpSong(commandUpdate, frames);
    }

    void ICutsceneCommandHost.ScriptEnded() => BeginFadeInTail();

}

internal enum HarpOfAgesEventStage
{
    Inactive,
    AwaitingPickup,
    PickupDelay,
    AwaitingTextOpen,
    AwaitingTextClose,
    FadeOut,
    BlackHold,
    NayruFlicker,
    Script,
    FadeInTail
}

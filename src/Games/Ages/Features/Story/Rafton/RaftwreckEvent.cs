
namespace Oracles;

/// <summary>Runs INTERAC_RAFTWRECK_CUTSCENE $9b:$00 in room $1:$a8.</summary>
internal sealed class RaftwreckEvent : RoomCutsceneCommandHost, IRoomEvent,
    ICutsceneCommandHost
{
    private const string Actor = "Raftwreck";
    private const string StateBinding = "wTmpcfc0.genericCutscene.state";
    private readonly RoomEventContext _context;
    private readonly RaftwreckEventDatabase _database = new();
    private CutsceneCommandRunner _runner;
    private readonly NativeScriptInputControl _input;
    private NativeEventScriptNpcRoomEntity? _controller;
    private readonly List<IRoomEntity> _children = [];
    private OracleRoomData? _room;
    private RaftRoomEntity? _raft;
    private Vector2 _lastPosition;
    private int _direction;
    private int _centerCounter;
    private int State
    {
        get => _context.Entities.RuntimeState.ReadWramByte(AgesWramAddress.wTmpcfc0);
        set => _context.Entities.RuntimeState.SetWramByte(AgesWramAddress.wTmpcfc0, checked((byte)value));
    }
    private int _flashPhase;
    private int _flashFrame;
    private int _paletteOffset;
    private bool _finishing;
    private bool _paletteFadeActive;
    private bool _oscillating;
    private bool _initializing;
    private bool _scriptEnded;
    private bool _active;
    private bool _ownsFlashFade;
    private int _effectSerial;

    internal RaftwreckEvent(RoomEventContext context)
    {
        _context = context;
        _runner = new CutsceneCommandRunner(this);
        _input = new(context.Entities.RuntimeState);
    }

    public bool HasState => _active;
    public bool BlocksGameplay => HasState;
    public bool MenusDisabled => HasState;
    internal int FlashFrame => _flashFrame;
    internal int FlashPhase => _flashPhase;
    internal int CenterCounter => _centerCounter;
    internal Vector2 PrecisePosition => _controller?.Npc.NativeState?.Position ?? _lastPosition;
    internal int Direction => _direction;
    internal RaftwreckEventDatabase Database => _database;

    internal IRoomEntity CreatePlacedActor(OracleRoomData room, NativeObjectInstruction source) =>
        new NativeEventScriptNpcRoomEntity(NpcCharacter.CreateLogicOnly(room, source),
            _context.Entities.RuntimeState, _context.Player, () => null,
            actor => InitializePlacedActor(actor, room), AdvancePlacedActor);

    private bool InitializePlacedActor(NativeEventScriptNpcRoomEntity actor, OracleRoomData room)
    {
        RaftwreckEventRecord record = _database.Record;
        if (_context.Rooms.SaveData.HasRoomFlag(record.Group, record.Room, record.RoomFlag))
        {
            actor.Delete();
            return false;
        }
        Cancel();
        _controller = actor;
        _room = room;
        _raft = _context.Entities.Entities<RaftRoomEntity>()
            .Concat(_context.Entities.OutgoingEntities<RaftRoomEntity>())
            .SingleOrDefault(entity => entity.LinkRiding);
        float ownerX = _raft?.PrecisePosition.X ?? _context.Player.PrecisePosition.X;
        SetPosition(new(Mathf.Floor(ownerX), record.InitialY));
        _direction = _raft?.Direction ?? OracleObjectMath.StrictCardinalDirectionIndex(_context.Player.FacingVector);
        _input.SetDisabledObjects(1);
        _input.SetMenuDisabled(1);
        _context.Player.RequestNativeState08Control(this);
        _context.Entities.RuntimeState.SetWramByte(0xcfd0, 0);
        _runner = new CutsceneCommandRunner(this, actor.Npc.NativeState!);
        _active = true;
        _initializing = true;
        // state-zero increments state without the state-one position copy.
        return false;
    }

    private void SetPosition(Vector2 position)
    {
        if (_controller?.Npc.NativeState is { } native) native.Position = position;
        _lastPosition = position;
    }

    public void UpdateFrame() { }

    private void AdvancePlacedActor(NativeEventScriptNpcRoomEntity actor)
    {
        if (!_active || !ReferenceEquals(_controller, actor)) return;
        if (_initializing)
        {
            if ((_context.Entities.RuntimeState.ReadWramByte(AgesWramAddress.wScrollMode) & 1) != 0)
                Initialize();
            _raft?.BeginRaftwreckControl(_context.Player, PrecisePosition);
            SynchronizeOwner();
            return;
        }
        if (_centerCounter > 0)
        {
            _centerCounter--;
            actor.WriteByte(0x46, _centerCounter);
            Vector2 position = PrecisePosition;
            NativeObjectMovement.ApplySpeed(_context.Entities.RuntimeState, ref position,
                _database.Record.InitialSpeed, _direction * 8);
            SetPosition(position);
            SynchronizeOwner();
            return;
        }
        if (!_runner.Active && !_scriptEnded)
        {
            _runner.Start(_database.Commands);
            _runner.SetInitialMotionRegisters(
                new CutsceneActorId(Actor), _database.Record.InitialSpeed, _direction * 8);
            actor.WriteByte(0x45, 2);
            // Substate1 installs the script after its move-on-zero update.
            SynchronizeOwner();
            return;
        }

        if (_runner.Active) _runner.AdvanceFrame();
        AdvancePaletteFade();
        AdvanceScreenFlashes();
        AdvanceFinish();
        if (HasState && _flashPhase >= 5 && !_finishing && State != 3)
            AdvanceOscillation();
        if (HasState)
        {
            actor.WriteByte(0x45, _finishing ? 8 : _flashPhase == 0 ? 2 : _flashPhase + 2);
            SynchronizeOwner();
        }
    }

    public void Cancel()
    {
        bool releaseControl = _active;
        foreach (var child in _children) _context.Entities.RetireEntity(child);
        _children.Clear();
        _lastPosition = PrecisePosition;
        _runner.Clear();
        if (_controller is { Finished: false } controller && GodotObject.IsInstanceValid(controller.Npc))
            controller.Delete();
        _controller = null;
        _runner = new CutsceneCommandRunner(this);
        if (releaseControl)
        {
            _raft?.CancelRaftwreckControl(_context.Player);
            _context.Player.CancelOwnedNativeState08(this);
            _context.Player.EndCutsceneControl(this);
        }
        _input.Cancel();
        _room?.ClearTemporaryBackgroundPalette(_context.AnimationTick());
        _room = null;
        _raft = null;
        _initializing = false;
        _centerCounter = 0;
        _flashPhase = 0;
        _flashFrame = 0;
        _finishing = false;
        _paletteFadeActive = false;
        _oscillating = false;
        _scriptEnded = false;
        _active = false;
        if (_ownsFlashFade)
            _context.Fade.Color = new Color(1, 1, 1, 0);
        _ownsFlashFade = false;
        _context.Player.EndCutsceneControl(this);
    }

    private void Initialize()
    {
        _initializing = false;
        float delta = PrecisePosition.X - _database.Record.CenterX;
        _direction = delta < 0 ? 1 : 3;
        _centerCounter = (Mathf.Abs(Mathf.FloorToInt(delta)) * 2) & 0xff;
        _controller!.WriteByte(0x45, 1);
        _controller.WriteByte(0x46, _centerCounter);
        _controller.WriteByte(0x49, _direction * 8);
        _controller.WriteByte(0x50, _database.Record.InitialSpeed);
    }

    private void SynchronizeOwner()
    {
        if (_raft is null)
            _context.Player.SetRaftwreckCutscenePosition(PrecisePosition, _direction);
        else
            _raft.SetRaftwreckPosition(_context.Player, PrecisePosition, _direction);
    }

    private void AdvancePaletteFade()
    {
        if (!_paletteFadeActive || _room is null)
            return;
        int candidate = _paletteOffset - 1;
        if (candidate < -16)
        {
            _paletteFadeActive = false;
            return;
        }
        _paletteOffset = candidate;
        _room.SetTemporaryBackgroundPaletteOffset(candidate);
    }

    private void RestartDarkenRoom()
    {
        _paletteOffset = -15;
        _room!.SetTemporaryBackgroundPaletteOffset(_paletteOffset);
        _paletteFadeActive = true;
    }

    private void AdvanceScreenFlashes()
    {
        if (State == 1 && _flashPhase == 0)
        {
            _flashPhase = 1;
            _flashFrame = 0;
            return;
        }
        if (_flashPhase is 1 or 3)
        {
            _flashFrame++;
            _paletteFadeActive = false;
            bool white = _flashFrame is 1 or 2 or 5 or 6 or 9 or 10;
            _ownsFlashFade = true;
            _context.Fade.Color = new Color(1, 1, 1, white ? 1 : 0);
            if (_flashFrame < 13)
                return;
            _context.Fade.Color = new Color(1, 1, 1, 0);
            _ownsFlashFade = false;
            RestartDarkenRoom();
            _runner.NativeCounter1 = _flashPhase == 1
                ? _database.Record.FirstFlashWait
                : _database.Record.SecondFlashWait;
            _flashPhase++;
            return;
        }
        if (_flashPhase == 2 && DecrementCounter1() == 0)
        {
            _flashPhase = 3;
            _flashFrame = 0;
        }
        else if (_flashPhase == 4 && DecrementCounter1() == 0)
        {
            _flashPhase = 5;
            State = 2;
        }
    }

    private int DecrementCounter1() =>
        _runner.NativeCounter1 = (_runner.NativeCounter1 - 1) & 0xff;

    private void AdvanceOscillation()
    {
        if (!_oscillating || (_context.Entities.FrameCounter & 7) != 0)
            return;
        int index = (_context.Entities.FrameCounter & 0x38) >> 3;
        SetPosition(PrecisePosition + new Vector2(0, unchecked((sbyte)_database.Record.YOscillation[index])));
    }

    private void AdvanceFinish()
    {
        if (!_finishing)
        {
            if (State != 3 || _flashPhase != 5)
                return;
            _finishing = true;
            _runner.NativeCounter1 = _database.Record.FinishWait;
            return;
        }
        if (DecrementCounter1() != 0)
            return;

        RaftwreckEventRecord record = _database.Record;
        _context.Sound.PlaySound(SoundId.SndCtrlFastFadeOut);
        _context.Rooms.SaveData.SetRoomFlag(
            record.Group, record.Room, record.RoomFlag);
        if (_raft is null)
            _context.Player.SetRaftwreckCutscenePosition(PrecisePosition, _direction);
        else
            _raft.FinishRaftwreck(_context.Player);
        _context.Player.EndCutsceneControl(this);
        Warp warp = new(
            record.Group, record.Room, -1, 0, 0,
            record.Group, record.DestinationRoom, record.DestinationPosition,
            record.DestinationParameter, record.DestinationTransition);
        _scriptEnded = false;
        _active = false;
        _input.Relinquish(); // the native load owns the terminal mask clearing.
        // interactionCode9b's terminal setWarpDestVariables does not
        // cancel the admitted state08 object before the destination load.
        _context.Transitions.ApplyWarpWithFadeOut(_context.Player, warp, preserveActiveState08: true);
    }

    private const int HelperId = 0x64;

    private void TrackChild(IRoomEntity child) => _children.Add(child);

    private void SpawnHelper(int subId)
    {
        var room = _room!;
        var helper = _context.Entities.TryAllocateInteraction(() =>
            new NativeEventScriptNpcRoomEntity(NpcCharacter.CreateLogicOnly(room.Group, room.Id,
                HelperId, subId, Vector2.Zero, room.AssetRoot), _context.Entities.RuntimeState,
                _context.Player, () => null, _ => false, AdvanceHelper));
        if (helper != null) TrackChild(helper);
    }

    private void AdvanceHelper(NativeEventScriptNpcRoomEntity helper)
    {
        int remaining = helper.ReadByte(0x46);
        if (remaining != 0)
        {
            helper.WriteByte(0x46, remaining - 1);
            return;
        }
        int subId = helper.Npc.Record.SubId;
        int index = helper.ReadByte(0x47);
        RaftwreckHelperRecord row = _database.Helper(subId)[index];
        helper.WriteByte(0x46, row.Counter);
        // Both object pools can be full. The source loads counter1 before
        // attempting allocation, then advances the row only on success.
        bool spawned = subId == 5 ? SpawnLightning(row) : SpawnWind(row, subId == 3 ? 0x50 : 0x78);
        if (!spawned) return;
        if (row.Counter != 0) helper.WriteByte(0x47, index + 1);
        else
        {
            if (subId == 5) State = 3;
            helper.Delete();
        }
    }

    private bool SpawnWind(RaftwreckHelperRecord row, int speed)
    {
        var room = _room!;
        var entity = _context.Entities.TryAllocateInteraction(() =>
        {
            RaftwreckEffectRecord effect = _database.Effect(row.EffectSubId);
            var record = new NpcRecord(room.Group, room.Id, HelperId, effect.SubId,
                row.Y, row.X, row.Index, 0, effect.Sprite, effect.TileBase, effect.Palette, 0,
                false, effect.Animation, effect.Animation, effect.Animation, effect.Animation,
                string.Empty, NpcImplementationClassification.EventOwned);
            var npc = NpcCharacter.CreateFromRecord(record, room.AssetRoot);
            npc.Name = $"RaftwreckWind{_effectSerial++}";
            npc.SetAnimationRate(0);
            npc.SetBlocksLink(false);
            return new NativeEventScriptNpcRoomEntity(npc, _context.Entities.RuntimeState, _context.Player,
                () => InteractionGraphicsHeaders.For(room.AssetRoot).Get(HelperId, effect.SubId),
                InitializeWind, AdvanceWind) { InitializationGraphicsOnlyOnRoomArrival = false };
        });
        if (entity == null) return false;
        entity.WriteByte(0x50, speed);
        TrackChild(entity);
        return true;
    }

    private bool InitializeWind(NativeEventScriptNpcRoomEntity wind)
    {
        wind.Npc.SetScriptAnimation(wind.Npc.Record.DownAnimation);
        wind.Npc.SetFixedDrawPriority(ObjectDrawPriority.BehindLinkZIndex);
        wind.Npc.SetScriptVisible(true);
        wind.WriteByte(0x5a, 0x82);
        wind.WriteByte(0x60, wind.Npc.CurrentAnimationCounter);
        wind.WriteByte(0x61, wind.Npc.CurrentAnimationParameter);
        LoadWindPreset(wind);
        return false;
    }

    private void LoadWindPreset(NativeEventScriptNpcRoomEntity wind)
    {
        int index = wind.ReadByte(0x47);
        if (index >= _database.Record.AnglePreset.Length) { wind.Delete(); return; }
        (int angle, int counter) = _database.Record.AnglePreset[index];
        wind.WriteByte(0x49, angle);
        wind.WriteByte(0x46, counter);
        wind.WriteByte(0x47, index + 1);
    }

    private void AdvanceWind(NativeEventScriptNpcRoomEntity wind)
    {
        wind.Npc.AdvanceAnimationUpdates(1);
        wind.WriteByte(0x60, wind.Npc.CurrentAnimationCounter);
        wind.WriteByte(0x61, wind.Npc.CurrentAnimationParameter);
        Vector2 position = wind.Npc.Position;
        NativeObjectMovement.ApplySpeed(_context.Entities.RuntimeState, ref position,
            wind.ReadByte(0x50), wind.ReadByte(0x49));
        wind.Npc.Position = position;
        if (wind.ReadByte(0x4d) >= 0xf0) { wind.Delete(); return; }
        int remaining = wind.ReadByte(0x46) - 1;
        wind.WriteByte(0x46, remaining);
        if (remaining == 0) LoadWindPreset(wind);
    }

    private bool SpawnLightning(RaftwreckHelperRecord row)
    {
        if (!_context.Entities.PartSlotAvailable) return false;
        var lightning = new LightningRoomEntity(_context, new(row.X, row.Y),
            subId: row.EffectSubId, var03: 1, onDebrisCreated: TrackChild, allocatedByGetFreePartSlot: true);
        lightning.Node.Name = $"RaftwreckLightning{_effectSerial++}";
        _context.Entities.AddEntity(lightning);
        TrackChild(lightning);
        return true;
    }

    public override RoomEventContext Context => _context;
    bool ICutsceneCommandHost.HasActorBinding(CutsceneActorId actor) =>
        actor.Value == Actor;
    bool ICutsceneCommandHost.GateOpen(string gate) => gate == "PaletteFade"
        ? !_paletteFadeActive
        : throw new InvalidOperationException($"Unknown raftwreck gate '{gate}'.");
    bool ICutsceneCommandHost.MemoryEquals(string binding, int value) =>
        binding == StateBinding
            ? State == value
            : throw new InvalidOperationException($"Unknown raftwreck memory '{binding}'.");
    void ICutsceneCommandHost.MoveActorAtSpeed(string actor, int speed, int angle)
    {
        if (actor != Actor) throw new InvalidOperationException($"Unknown raftwreck actor '{actor}'.");
        Vector2 position = PrecisePosition;
        NativeObjectMovement.ApplySpeed(_context.Entities.RuntimeState, ref position, speed, angle);
        SetPosition(position);
    }
    void ICutsceneCommandHost.WriteObjectByte(string actor, int address, int value)
    {
        if (actor != Actor || address != 0x38 || value is not (0 or 1))
            throw new InvalidOperationException($"Unsupported raftwreck object write {actor}.${address:x2}=${value:x2}.");
        _oscillating = value != 0;
    }
    void ICutsceneCommandHost.WriteMemory(string binding, int value)
    {
        if (binding == StateBinding && value == 1) State = value;
        else if (binding is "hSprPaletteSources" or "hDirtySprPalettes" && value == 0) { }
        else throw new InvalidOperationException($"Unsupported raftwreck memory write '{binding}'=${value:x2}.");
    }
    void ICutsceneCommandHost.RunNativeHandler(string handler)
    {
        switch (handler)
        {
            case "SetLinkUp": _direction = 0; break;
            case "SetLinkRight": _direction = 1; break;
            case "DarkenRoom":
                _paletteOffset = 0;
                _room!.SetTemporaryBackgroundPaletteOffset(0);
                _paletteFadeActive = true;
                break;
            case "SpawnHelper03": SpawnHelper(3); break;
            case "SpawnHelper04": SpawnHelper(4); break;
            case "SpawnHelper05": SpawnHelper(5); break;
            default: throw new InvalidOperationException($"Unknown raftwreck native handler '{handler}'.");
        }
    }
    void ICutsceneCommandHost.ScriptEnded() => _scriptEnded = true;

}

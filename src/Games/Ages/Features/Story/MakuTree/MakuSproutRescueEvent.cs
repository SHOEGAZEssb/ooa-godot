
namespace Oracles;

/// <summary>
/// Full room $1:$38 Maku Sprout rescue: four synchronized interaction-script
/// owners, dynamic masked-Moblin combat, and the four-step opening gate.
/// </summary>
internal sealed class MakuSproutRescueEvent :
    RoomCutsceneCommandHost, IRoomEntryEvent, ICutsceneCommandHost
{

    private readonly RoomEventContext _context;
    private readonly MakuSproutRescueDatabase _database = new();
    private readonly MakuSproutRescueDatabaseEventRecord _record;
    private CutsceneCommandRunner _sproutRunner;
    private CutsceneCommandRunner _controllerRunner;
    private CutsceneCommandRunner _leftRunner;
    private CutsceneCommandRunner _rightRunner;
    private readonly Dictionary<string, OracleObjectPosition> _objectPositions =
        new(StringComparer.Ordinal);
    private NativeEventScriptNpcRoomEntity? _controller;
    private NpcCharacter? _sprout;
    private NpcCharacter? _leftMoblin;
    private NpcCharacter? _rightMoblin;
    private MakuSproutRescueEventStage _stage;
    private int _cutsceneState;
    private int _moblinSync;
    private bool _buttonSensitive;
    private bool _screenTransitionsDisabled;
    private enum LinkApproach { Idle, Moving, Returning }
    private LinkApproach _approach;
    private byte _closedGateTile;

    public MakuSproutRescueEvent(RoomEventContext context)
    {
        _context = context;
        _record = _database.Record;
        _sproutRunner = new CutsceneCommandRunner(this);
        _controllerRunner = new CutsceneCommandRunner(this);
        _leftRunner = new CutsceneCommandRunner(this);
        _rightRunner = new CutsceneCommandRunner(this);
    }

    public bool HasState => _stage is MakuSproutRescueEventStage.Running or MakuSproutRescueEventStage.NpcLoop;
    public bool BlocksGameplay => HasState && InputControlHeld;
    public bool RequiresRoomEventUpdate => false;
    public bool ScreenTransitionsDisabled => _screenTransitionsDisabled;
    internal MakuSproutRescueEventStage Stage => _stage;
    internal int CutsceneState => _cutsceneState;
    internal MakuSproutRescueDatabase Database => _database;

    public bool Matches(int group, OracleRoomData room)
    {
        OracleSaveData save = _context.Rooms.SaveData;
        return group == _record.Group && room.Id == _record.Room &&
            save.MakuTreeState >= _record.StateMin &&
            save.MakuTreeState <= _record.StateMax &&
            !save.HasGlobalFlag(_record.SavedFlag);
    }

    public void Start(OracleRoomData _)
    {
        Cancel();
        _sprout = _context.RequireNpc(
            _record.Group, _record.Room, _record.SproutId, _record.SproutSubId,
            "INTERAC_MAKU_SPROUT");
        _objectPositions["Sprout"] =
            OracleObjectMovement.Shared.PositionFromPixels(_sprout.Position);
        _stage = MakuSproutRescueEventStage.Running;
        var actor = CreateScriptEntity(_sprout, InitializeSprout, AdvanceSprout);
        _context.Entities.ReplacePlacedNpcDispatch<MakuSproutRoomEntity>(_sprout, actor);
    }

    private NativeEventScriptNpcRoomEntity CreateScriptEntity(NpcCharacter npc,
        Func<NativeEventScriptNpcRoomEntity, bool> initialize,
        Action<NativeEventScriptNpcRoomEntity> advance)
    {
        var entity = new NativeEventScriptNpcRoomEntity(npc, _context.Entities.RuntimeState,
            _context.Player, () => npc.IsLogicOnly ? null :
                InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot).Get(npc.Record.Id, npc.Record.SubId),
            initialize, advance);
        entity.InitializationGraphicsOnlyOnRoomArrival = false;
        return entity;
    }

    private bool InitializeSprout(NativeEventScriptNpcRoomEntity actor)
    {
        // makuSprout.s: subid00 switches to subid01 for states 1 and 2,
        // initializes graphics and runs the script once before the state1 tail.
        actor.WriteByte(0x42, 1);
        actor.WriteByte(0x7d, 1);
        actor.WriteByte(0x40, actor.ReadByte(0x40) | 0x80);
        actor.SetHighTextIndex(5);
        actor.Npc.ShowInitializedPresentation();
        _sproutRunner = new CutsceneCommandRunner(this, actor.Npc.NativeState);
        _sproutRunner.Start(_database.Sprout);
        _sproutRunner.AdvanceFrame();
        return true;
    }

    private void AdvanceSprout(NativeEventScriptNpcRoomEntity actor)
    {
        actor.Npc.AnimateAsNpcOneUpdate(_context.Player);
        // visible &= $8f following interactionAnimateAsNpc.
        actor.Npc.SetTerrainEffectsEnabled(false);
        _sproutRunner.AdvanceFrame();
    }

    private NativeEventScriptNpcRoomEntity? SpawnLogicActor(int id, int subId, Vector2 position,
        Func<NativeEventScriptNpcRoomEntity, bool> initialize,
        Action<NativeEventScriptNpcRoomEntity> advance) =>
        _context.Entities.TryAllocateInteraction(() => CreateScriptEntity(
            NpcCharacter.CreateLogicOnly(_record.Group, _record.Room, id, subId, position,
                AgesGameContent.AssetRoot), initialize, advance));

    private bool InitializeController(NativeEventScriptNpcRoomEntity actor)
    {
        _controller = actor;
        _moblinSync = 0;
        _controllerRunner = new CutsceneCommandRunner(this, actor.Npc.NativeState);
        _controllerRunner.Start(_database.Controller);
        return true;
    }

    private void AdvanceController(NativeEventScriptNpcRoomEntity actor)
    {
        _controllerRunner.AdvanceFrame();
        if (_controllerRunner.Active) return;
        actor.Delete();
        _controller = null;
        _stage = MakuSproutRescueEventStage.Completed;
        _sprout = null;
    }

    internal bool TryInteractNpc(NpcCharacter npc)
    {
        if (!_buttonSensitive || _sprout is null || !ReferenceEquals(npc, _sprout))
            return false;
        _context.ShowDialogue(_record.PostText, sourceTextId: _record.PostTextId);
        return true;
    }

    public void UpdateFrame() { }

    public void UpdateSpecialObjectFrame()
    {
        // Link's special object runs before the controller tests w1Link.id.
        if (HasState && _approach != LinkApproach.Idle) MoveLinkToMaku();
    }

    public void Cancel()
    {
        _sproutRunner.Clear();
        _controllerRunner.Clear();
        _leftRunner.Clear();
        _rightRunner.Clear();
        ReleaseInputControl();
        _controller = null;
        _sprout = null;
        _leftMoblin = null;
        _rightMoblin = null;
        _objectPositions.Clear();
        _stage = MakuSproutRescueEventStage.Inactive;
        _cutsceneState = 0;
        _moblinSync = 0;
        _buttonSensitive = false;
        _screenTransitionsDisabled = false;
        _approach = LinkApproach.Idle;
    }

    private void ConfigureSavedSprout(NpcCharacter sprout)
    {
        MakuSproutRescueDatabaseActorRecord actor = _database.Actors["Sprout"];
        sprout.SetScriptAnimation(actor.UpAnimation);
        sprout.SetCollisionRadii(8, 8);
        sprout.SetDialogue(_record.PostTextId, _record.PostText, canFace: false);
    }

    private NpcCharacter? SpawnMoblin(string actorName, bool left)
    {
        var source = _database.Actors[actorName];
        var entity = _context.Entities.TryAllocateInteraction(() =>
        {
            var npc = NpcCharacter.CreateFromRecord(source.ToNpcRecord(_record.Group, _record.Room),
                AgesGameContent.AssetRoot);
            npc.Name = actorName;
            return CreateScriptEntity(npc, actor =>
            {
                actor.Npc.ShowInitializedPresentation();
                var runner = new CutsceneCommandRunner(this, actor.Npc.NativeState);
                runner.Start(left ? _database.MoblinLeft : _database.MoblinRight);
                if (left) _leftRunner = runner; else _rightRunner = runner;
                return true;
            }, actor => AdvanceMoblin(actor, left));
        });
        if (entity is null) return null;
        _objectPositions[actorName] = OracleObjectMovement.Shared.PositionFromPixels(entity.Npc.Position);
        return entity.Npc;
    }

    private void AdvanceMoblin(NativeEventScriptNpcRoomEntity actor, bool left)
    {
        var runner = left ? _leftRunner : _rightRunner;
        runner.AdvanceFrame();
        if (!runner.Active)
        {
            actor.Delete();
            if (left) _leftMoblin = null; else _rightMoblin = null;
            return;
        }
        if (actor.ReadByte(0x7f) == 0) actor.Npc.AdvanceAnimationUpdates(1);
        actor.Npc.PushPlayerAwayAndUpdateDrawPriority(_context.Player);
    }

    private static Vector2 PackedCenter(int packed) => new(
        (packed & 0x0f) * OracleRoomData.MetatileSize + 8,
        (packed >> 4) * OracleRoomData.MetatileSize + 8);

    private bool InitializeGate(NativeEventScriptNpcRoomEntity actor)
    {
        _closedGateTile = _context.Rooms.CurrentRoom.GetMetatile(PackedCenter(_record.GateInnerLeft));
        SetInterleaved(_record.GateInnerLeft, 3);
        SetInterleaved(_record.GateInnerRight, 1);
        GateBurst(0x74, 0x48, 0x58);
        actor.WriteByte(0x46, _record.GateCounter);
        return false;
    }

    private void AdvanceGate(NativeEventScriptNpcRoomEntity actor)
    {
        int counter = actor.ReadByte(0x46) - 1;
        actor.WriteByte(0x46, counter);
        if (counter != 0) return;

        int state = actor.ReadByte(0x44);
        switch (state)
        {
            case 1:
                SetOrdinaryGateTile(_record.GateInnerLeft);
                SetOrdinaryGateTile(_record.GateInnerRight);
                GateBurst(0x74, 0x40, 0x60);
                break;
            case 2:
                SetInterleaved(_record.GateLeft, 3);
                SetInterleaved(_record.GateRight, 1);
                GateBurst(0x74, 0x38, 0x68);
                break;
            case 3:
                SetOrdinaryGateTile(_record.GateLeft);
                SetOrdinaryGateTile(_record.GateRight);
                GateBurst(0x74, 0x30, 0x70);
                _context.Rooms.SaveData.SetRoomFlag(_record.Group, _record.Room, (byte)_record.RoomFlag);
                actor.Delete();
                return;
        }
        actor.WriteByte(0x44, state + 1);
        actor.WriteByte(0x46, _record.GateCounter);
    }

    private void SetInterleaved(int packed, int type) =>
        _context.Rooms.CurrentRoom.SetInterleavedMetatile(
            PackedCenter(packed), (byte)_record.ClearTile, _closedGateTile,
            type, _context.AnimationTick());

    private void SetOrdinaryGateTile(int packed) =>
        _context.Rooms.CurrentRoom.SetPositionTileAndCollision(
            PackedCenter(packed), (byte)_record.ClearTile, null,
            _context.AnimationTick());

    private void GateBurst(int y, int x1, int x2)
    {
        bool allPuffs = true;
        foreach (Vector2 position in new[]
        {
            new Vector2(x1, y), new Vector2(x2, y),
            new Vector2(x1, y + 8), new Vector2(x2, y + 8)
        })
        {
            if (_context.Entities.TryCreateInteraction(new PuzzlePuffSpawn(position, SoundId.SndPoof)) is null)
            { allPuffs = false; break; }
        }
        if (allPuffs) _context.Sound.PlaySound(SoundId.SndKillEnemy);
        _context.Entities.BeginScreenShake(_record.ShakeCounter);
        _context.Sound.PlaySound(SoundId.SndDoorClose);
    }

    private NpcCharacter Actor(string name) => name switch
    {
        "Sprout" when _sprout is not null => _sprout,
        "MoblinLeft" when _leftMoblin is not null => _leftMoblin,
        "MoblinRight" when _rightMoblin is not null => _rightMoblin,
        _ => throw UnsupportedCommand($"resolve actor '{name}'")
    };

    public override RoomEventContext Context => _context;
    bool ICutsceneCommandHost.HasActorBinding(CutsceneActorId actor) =>
        actor.Value is "Sprout" or "MoblinLeft" or "MoblinRight";

    public override bool RoomFlagSet(int flag) =>
        _context.Rooms.SaveData.HasRoomFlag(_record.Group, _record.Room, (byte)flag);

    public override int ReadMemory(string binding) =>
        binding switch
        {
            "CutsceneState" => _cutsceneState,
            "MoblinSync" => _moblinSync,
            "RoomEnemyCount" => _context.Entities.RoomEnemyCount,
            "PlayerMoveComplete" => _approach == LinkApproach.Idle ? 1 : 0,
            "LinkInsideRoom" => _context.Player.Position is { X: >= 0x14 and < 0x98, Y: >= 0x22 and < 0x76 } ? 1 : 0,
            _ => base.ReadMemory(binding)
        };

    void ICutsceneCommandHost.ShowText(int textId, string message) =>
        _context.ShowDialogue(message, sourceTextId: textId);

    void ICutsceneCommandHost.SetActorAnimation(
        string actor, int animation, string encodedAnimation) =>
        Actor(actor).SetScriptAnimation(encodedAnimation);

    void ICutsceneCommandHost.SetActorMovementAnimation(
        string actor, int angle, string encodedAnimation) =>
        Actor(actor).SetScriptAnimation(encodedAnimation);

    public override void InitializeActorCollisionRadii(string actor) =>
        Actor(actor).InitializeCollisionRadii();

    void ICutsceneCommandHost.SetActorCollisionRadii(
        string actor, int radiusY, int radiusX)
    {
        var npc = Actor(actor);
        npc.SetCollisionRadii(radiusY, radiusX);
        if (npc.NativeState is { } state) { state[0x66] = radiusY; state[0x67] = radiusX; }
    }

    void ICutsceneCommandHost.SetActorButtonSensitive(string actor)
    {
        if (actor != "Sprout")
            throw UnsupportedCommand($"set {actor} A-button sensitivity");
        _buttonSensitive = true;
        var sprout = Actor(actor);
        ConfigureSavedSprout(sprout);
        sprout.SetScriptButtonSensitive(true);
    }

    void ICutsceneCommandHost.MoveActorAtSpeed(string actor, int speed, int angle)
    {
        OracleObjectPosition position = _objectPositions[actor];
        position = OracleObjectMovement.Shared.ApplySpeed(
            position, speed, angle);
        _objectPositions[actor] = position;
        Actor(actor).SetStatePosition(position.PixelPosition);
    }

    void ICutsceneCommandHost.SetActorZ(string actor, int zFixed)
    {
        var npc = Actor(actor);
        npc.NativeState?.SetWord(0x4e, zFixed);
        npc.SetScriptDrawOffset(new Vector2(0, zFixed >> 8));
    }

    void ICutsceneCommandHost.SetActorVisible(string actor, bool visible) =>
        Actor(actor).SetScriptVisible(visible);

    void ICutsceneCommandHost.WriteObjectByte(
        string actor, int address, int value)
    {
        if (address != 0x3f || value is not (0 or 1))
            throw UnsupportedCommand($"write {actor}.${address:x2}=${value:x2}");
        Actor(actor).NativeState![0x7f] = value;
        Actor(actor).SetAnimationRate(value == 0 ? 1.0f : 0.0f);
    }

    Vector2 ICutsceneCommandHost.GetActorPosition(CutsceneActorId actor) =>
        Actor(actor.Value).Position;

    void ICutsceneCommandHost.SetActorPosition(
        CutsceneActorId actor,
        Vector2 position,
        Vector2 facingDelta,
        Vector2 movement)
    {
        _objectPositions[actor.Value] =
            OracleObjectMovement.Shared.PositionFromPixels(position);
        Actor(actor.Value).SetStatePosition(position);
    }

    void ICutsceneCommandHost.WriteMemory(string binding, int value)
    {
        if (binding != "CutsceneState")
            throw UnsupportedCommand($"write '{binding}'=${value:x2}");
        _cutsceneState = value;
    }

    void ICutsceneCommandHost.OrRoomFlag(int flag) =>
        _context.Rooms.SaveData.SetRoomFlag(
            _record.Group, _record.Room, (byte)flag);

    void ICutsceneCommandHost.RunNativeHandler(string handler)
    {
        switch (handler)
        {
            case "SpawnController":
                SpawnLogicActor(0x6b, 4, new(_record.ControllerX, _record.ControllerY),
                    InitializeController, AdvanceController);
                break;
            case "RestartSound":
                _context.Sound.RestartSound();
                break;
            case "DisableScreenTransitions":
                _screenTransitionsDisabled = true;
                break;
            case "LoadMoblins":
                _leftMoblin = SpawnMoblin("MoblinLeft", left: true);
                _rightMoblin = SpawnMoblin("MoblinRight", left: false);
                break;
            case "SpawnInitialPuff":
                _context.Entities.TryCreateInteraction(new PuzzlePuffSpawn(
                    new Vector2(0x28, 0x58), SoundId.SndPoof));
                break;
            case "PlayDisasterMusic":
                _context.Sound.PlaySound(SoundId.MusDisaster);
                break;
            case "SetLinkUp":
                // setLinkToState08AndSetDirection: direction first, ground
                // animation reset now, then forced state on Link's next visit.
                _context.Player.Face(Vector2I.Up);
                _context.Player.PutOnGroundForScript();
                _context.Player.RequestNativeState08Control(this);
                break;
            case "MoveLinkToPosition":
                _context.Player.BeginCutsceneControl(owner: this);
                _approach = LinkApproach.Moving;
                break;
            case "WriteMakuMapText":
                _context.Rooms.SaveData.SetMakuMapTextPast(_record.MapTextLow);
                break;
            case "IncMakuState":
                _context.Rooms.SaveData.SetMakuTreeState(
                    Math.Min(0xff, _context.Rooms.SaveData.MakuTreeState + 1));
                break;
            case "LayoutSwap":
                _context.Rooms.SaveData.SetRoomFlag(
                    0, 0x38, OracleSaveData.RoomFlagLayoutSwap, false);
                _context.Rooms.SaveData.SetRoomFlag(
                    1, 0x48, OracleSaveData.RoomFlagLayoutSwap);
                break;
            case "ResetMusic":
                _context.Sound.PlayRoomMusic(_record.Group, _record.Room);
                break;
            case "SpawnGateOpening":
                SpawnLogicActor(0x76, 1, Vector2.Zero, InitializeGate, AdvanceGate);
                break;
            case "EnableScreenTransitions":
                _screenTransitionsDisabled = false;
                break;
            case "EnterNpcLoop":
                _stage = MakuSproutRescueEventStage.NpcLoop;
                break;
            case "FaceMoblinLeft":
                Actor("MoblinLeft").SetFacingDirection(RoomEventResources.DirectionToward(
                    Actor("MoblinLeft").Position, _context.Player.Position));
                break;
            case "FaceMoblinRight":
                Actor("MoblinRight").SetFacingDirection(RoomEventResources.DirectionToward(
                    Actor("MoblinRight").Position, _context.Player.Position));
                break;
            case "AddMoblinSync":
                _moblinSync++;
                break;
            case "IncrementCutsceneState":
                _cutsceneState++;
                break;
            case "SpawnMaskedMoblinLeft":
                SpawnMaskedMoblin(_leftMoblin);
                break;
            case "SpawnMaskedMoblinRight":
                SpawnMaskedMoblin(_rightMoblin);
                break;
            default:
                throw UnsupportedCommand($"run native handler '{handler}'");
        }
    }

    public override bool GateOpen(string gate)
    {
        if (gate != "TouchIgnoringHeight") return base.GateOpen(gate);
        // scriptCmd_checkCollidedWithLink_ignoreZ continues on carry,
        // and publishes Link's protection and cleared recoil on contact.
        var controller = _controller ?? throw new InvalidOperationException("Missing rescue controller.");
        controller.Npc.SetCollisionRadii(_record.TriggerRadiusY, _record.TriggerRadiusX);
        controller.WriteByte(0x66, _record.TriggerRadiusY);
        controller.WriteByte(0x67, _record.TriggerRadiusX);
        return _context.Player.CheckScriptCollisionIgnoringHeight(controller.Npc.ObjectCollisionBounds);
    }

    // Each admitted actor owns its script tail. Moblins and the controller
    // delete only after scriptend; the sprout switches to its NPC loop.
    public override void ScriptEnded() { }

    private void MoveLinkToMaku()
    {
        if (_approach == LinkApproach.Returning)
        {
            _context.Player.EndCutsceneControl(this);
            _approach = LinkApproach.Idle;
            return;
        }
        Vector2 position = _context.Player.Position;
        Vector2 movement;
        Vector2I direction;
        if (position.Y != 0x38)
        {
            direction = position.Y < 0x38 ? Vector2I.Down : Vector2I.Up;
            movement = direction;
        }
        else if (position.X != 0x50)
        {
            direction = position.X < 0x50 ? Vector2I.Right : Vector2I.Left;
            movement = direction;
        }
        else
        {
            // linkCutscene_updateAngleOnPath processes path 0's final
            // zero-distance Y=$38 waypoint before seeing $ff. That waypoint
            // deliberately changes Link's direction to DIR_UP.
            _context.Player.AdvanceCutsceneMovement(Vector2.Zero, Vector2I.Up);
            _approach = LinkApproach.Returning;
            return;
        }
        _context.Player.AdvanceCutsceneMovement(movement, direction);
    }

    private void SpawnMaskedMoblin(NpcCharacter? actor)
    {
        if (actor is null)
            throw UnsupportedCommand("replace missing scripted Moblin");
        Vector2 position = actor.Position;
        _context.Entities.TrySpawnCountedEnemy(EnemyId.MaskedMoblin, 0, position,
            "scripts/ages/scriptHelper.s:moblin_spawnEnemyHere");
    }

}

internal enum MakuSproutRescueEventStage
{
    Inactive,
    Running,
    NpcLoop,
    Completed
}

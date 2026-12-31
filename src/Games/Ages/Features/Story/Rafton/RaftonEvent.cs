
namespace Oracles;

/// <summary>
/// INTERAC_RAFTON $69:$00/$01, rafton_subid00Script, and
/// rafton_subid01Script in the two rooms of Rafton's house.
/// </summary>
internal sealed class RaftonEvent :
    InteractiveInfiniteScriptHost<RaftonCharacter>,
    IRoomEntryEvent,
    ICutsceneCommandHost
{
    private const string ActorName = "Rafton";

    private readonly RaftonEventDatabase _database = new();
    private readonly RaftonEventRecord _record;
    private NativeEventScriptNpcRoomEntity? _actor;
    private IRoomEntity? _exclamation;
    private bool _rightRoom;
    private bool _d3EssenceObtained;
    private int _behaviour;
    private int _loadedTextId;

    internal RaftonEvent(RoomEventContext context) : base(context, ActorName)
    {
        _record = _database.Record;
    }

    internal RaftonEventDatabase Database => _database;
    internal int Behaviour => _behaviour;
    internal int LoadedTextId => _loadedTextId;
    public bool RequiresRoomEventUpdate => false;

    internal IRoomEntity CreatePlacedActor(NpcRecord record)
    {
        var rafton = new RaftonCharacter
        {
            Name = $"Npc_{record.Id:x2}_{record.SubId:x2}",
            ZIndex = ObjectDrawPriority.BehindLinkZIndex
        };
        rafton.InitializeRafton(record, _record);
        // room flag $80 rejects before graphics; the changed-rooms check
        // rejects after the source graphics request.
        rafton.SetFlagVisible(Selected(record));
        rafton.DeferNativeGraphics();
        return new NativeEventScriptNpcRoomEntity(rafton, Context.Entities.RuntimeState, Context.Player,
            () => Context.Rooms.SaveData.HasRoomFlag(record.Group, record.Room, OracleSaveData.RoomFlag80)
                ? null : InteractionGraphicsHeaders.For(rafton.AssetRoot).Get(record.Id, record.SubId),
            InitializeActor, AdvanceActor);
    }

    private bool Selected(NpcRecord record) =>
        !Context.Rooms.SaveData.HasRoomFlag(record.Group, record.Room, OracleSaveData.RoomFlag80) &&
        (record.SubId == _record.RightSubId) == Context.Rooms.SaveData.HasGlobalFlag(_record.ChangedRoomsFlag);

    private bool InitializeActor(NativeEventScriptNpcRoomEntity actor)
    {
        var rafton = (RaftonCharacter)actor.Npc;
        if (!Selected(rafton.Record))
        {
            actor.Delete();
            return false;
        }
        // A selected outgoing state-zero actor still initializes during
        // scrolling, but remains frozen thereafter. Only the incoming actor
        // can own this room's interpreter binding.
        bool right = rafton.Record.SubId == _record.RightSubId;
        int behaviour = right ? 0 : ResolveLeftBehaviour(Context.Rooms.SaveData);
        actor.SetHighTextIndex(0x27);
        actor.WriteByte(0x78, behaviour);
        actor.WriteByte(0x5a, 0xc2);
        rafton.SetFlagVisible(true);
        if (!Context.Entities.IsOutgoingEntity(actor))
        {
            Cancel();
            _actor = actor;
            _rightRoom = right;
            _behaviour = right ? -1 : behaviour;
            StartInfiniteScript(rafton, right ? _database.RightCommands : _database.LeftCommands,
                _record.InitialScriptUpdates, bindNativeState: true);
        }
        rafton.InitializeDeferredGraphics();
        rafton.SetScriptVisible(true);
        rafton.SetExplicitDrawPriority(ObjectDrawPriority.BehindLinkZIndex, withTerrainEffects: true);
        return false;
    }

    public bool Matches(int group, OracleRoomData room) =>
        group == _record.Group &&
        room.Id is var roomId &&
        (roomId == _record.LeftRoom || roomId == _record.RightRoom);

    public void Start(OracleRoomData room)
    {
        Cancel();
        if (Context.Rooms.ActiveGroup != _record.Group ||
            room.Id != _record.LeftRoom && room.Id != _record.RightRoom)
        {
            throw new InvalidOperationException(
                $"INTERAC_RAFTON cannot initialize in " +
                $"{Context.Rooms.ActiveGroup:x}:{room.Id:x2}.");
        }

    }

    public override void UpdateFrame() { }

    private void AdvanceActor(NativeEventScriptNpcRoomEntity actor)
    {
        if (!ReferenceEquals(actor, _actor) || ScriptActor is not { } rafton) return;
        // $69:$01 animates before the script; $69:$00 runs the script
        // first and selects its animation tail from the state-zero behaviour.
        if (_rightRoom) rafton.AdvanceAsNpc(Context.Player);
        AdvanceInfiniteScript();
        if (!_rightRoom && !actor.Finished) AdvanceLeftNativeAnimation(rafton);
    }

    public override int ReadMemory(string binding)
    {
        if (binding != "RaftonBehaviour")
        {
            throw new InvalidOperationException(
                $"rafton_subid00Script cannot read '{binding}'.");
        }
        return _actor?.ReadByte(0x78) ?? _behaviour;
    }

    public override bool MemoryEquals(string binding, int value)
    {
        if (binding != "D3EssenceObtained" || value != 1)
        {
            throw new InvalidOperationException(
                $"rafton_subid01Script cannot compare '{binding}' with ${value:x2}.");
        }
        return _d3EssenceObtained;
    }

    public override bool RoomFlagSet(int flag)
    {
        if (!_rightRoom || flag != _record.RoomFlag)
        {
            throw new InvalidOperationException(
                $"rafton_subid01Script cannot read room flag ${flag:x2}.");
        }
        return Context.Rooms.SaveData.HasRoomFlag(
            _record.Group, _record.RightRoom, (byte)flag);
    }

    public override bool TextOptionEquals(int value)
    {
        if (value != 0 || !Context.TryTakeDialogueChoice(out int choice))
        {
            throw new InvalidOperationException(
                "Rafton text-option branch has no supported completed choice.");
        }
        return choice == value;
    }

    public override void ShowText(int textId, string message)
    {
        if (message != _database.Text(textId))
        {
            throw new InvalidOperationException(
                $"Rafton TX_{textId:x4} payload diverges from imported text.");
        }
        if (textId is 0x2703 or 0x2711)
            Context.ShowChoiceDialogue(message, sourceTextId: textId);
        else
            Context.ShowDialogue(message, sourceTextId: textId);
    }

    public override void ShowLoadedText()
    {
        if (_loadedTextId == 0)
        {
            throw new InvalidOperationException(
                "Rafton attempted showloadedtext before settextid.");
        }
        Context.ShowDialogue(_database.DialogueText(_loadedTextId), sourceTextId: _loadedTextId);
    }

    public override void WriteMemory(string binding, int value)
    {
        if (binding != "LoadedText" || value is not (
                0x2700 or 0x2701 or 0x2706 or 0x2708 or 0x270a))
        {
            throw new InvalidOperationException(
                $"Rafton cannot write '{binding}'=${value:x4}.");
        }
        _ = _database.Text(value);
        _loadedTextId = value;
        ScriptActor?.NativeState?.SetWord(0x72, value);
    }

    public override void SetActorAnimation(
        string actor,
        int animation,
        string encodedAnimation)
    {
        if (encodedAnimation != _record.Animation(animation))
        {
            throw new InvalidOperationException(
                $"Rafton animation ${animation:x2} payload diverged from metadata.");
        }
        RequireScriptActor(actor).SetDirection(animation);
    }

    public override void SetActorMovementAnimation(
        string actor,
        int angle,
        string encodedAnimation)
    {
        if (angle != _record.RightAngle ||
            encodedAnimation != _record.Animation(1))
        {
            throw new InvalidOperationException(
                $"Rafton movement animation for angle ${angle:x2} changed.");
        }
        RequireScriptActor(actor).SetDirection(1);
    }

    public override void InitializeActorCollisionRadii(string actor) =>
        RequireScriptActor(actor).InitializeCollisionRadii(OracleGame.Ages);

    public override void SetActorCollisionRadii(
        string actor,
        int radiusY,
        int radiusX)
    {
        if (radiusY != _record.CollisionRadiusY ||
            radiusX != _record.CollisionRadiusX)
        {
            throw new InvalidOperationException(
                $"Rafton initialized unexpected collision radii " +
                $"${radiusY:x2}/${radiusX:x2}.");
        }
        RequireScriptActor(actor).SetCollisionRadii(radiusY, radiusX);
    }

    public override void MoveActorAtSpeed(string actor, int speed, int angle)
    {
        if (speed != _record.Speed || angle != _record.RightAngle)
        {
            throw new InvalidOperationException(
                $"Unsupported Rafton movement ${speed:x2}/${angle:x2}.");
        }
        RaftonCharacter rafton = RequireScriptActor(actor == "Self" ? ActorName : actor);
        rafton.SetStatePosition(NativeObjectMovement.ApplySpeed(
            Context.Entities.RuntimeState, OracleObjectPosition.FromPixels(rafton.Position), speed, angle).PrecisePosition);
    }

    public override void WriteObjectByte(
        string actor,
        int address,
        int value)
    {
        if (address != _record.AnimationCounterAddress ||
            value != _record.FreezeCounter)
        {
            throw new InvalidOperationException(
                $"Rafton cannot write Interaction.${address:x2}=${value:x2}.");
        }
        RequireScriptActor(actor).SetAnimationCounter(value);
    }

    public override void SetGlobalFlag(int flag)
    {
        if (flag != _record.GaveRopeFlag &&
            flag != _record.ChangedRoomsFlag)
        {
            throw new InvalidOperationException(
                $"rafton_subid00Script cannot set global flag ${flag:x2}.");
        }
        base.SetGlobalFlag(flag);
    }

    public override void RunNativeHandler(string handler)
    {
        switch (handler)
        {
            case "TurnToFaceLink":
                RequireScriptActor(ActorName).FaceLink(Context.Player);
                return;

            case "CreateExclamationMark":
                CreateExclamation();
                return;

            case "LoseChevalRope":
                if (!Context.Inventory.LoseTreasure(_record.ChevalRopeTreasure))
                {
                    throw new InvalidOperationException(
                        "rafton_subid00Script tried to lose an unowned Cheval Rope.");
                }
                return;

            case "CheckD3Essence":
                _d3EssenceObtained =
                    (Context.Inventory.Essences & _record.D3EssenceMask) != 0;
                return;

            default:
                throw new InvalidOperationException(
                    $"Unknown INTERAC_RAFTON native handler '{handler}'.");
        }
    }

    public override void ScriptEnded()
    {
        if (_rightRoom || _behaviour != 4 ||
            !Context.Rooms.SaveData.HasGlobalFlag(_record.ChangedRoomsFlag))
        {
            throw new InvalidOperationException(
                "INTERAC_RAFTON ended outside its completed room-move path.");
        }
        RaftonCharacter rafton = RequireScriptActor(ActorName);
        rafton.SetScriptButtonSensitive(false);
        ClearPendingActorButton();
        _actor?.Delete();
    }

    protected override void ResetEventState()
    {
        if (_exclamation is IRoomEntityLifetime { Finished: false } effect)
            Context.Entities.RetireEntity((IRoomEntity)effect);
        _exclamation = null;
        _actor = null;
        _rightRoom = false;
        _d3EssenceObtained = false;
        _behaviour = 0;
        _loadedTextId = 0;
    }

    private int ResolveLeftBehaviour(OracleSaveData save)
    {
        if (Context.Inventory.HasTreasure(_record.IslandChartTreasure))
            return 4;
        if (save.HasGlobalFlag(_record.GaveRopeFlag))
            return 3;
        if (Context.Inventory.HasTreasure(_record.ChevalRopeTreasure))
            return 2;
        return (Context.Inventory.Essences & _record.D2EssenceMask) != 0 ? 1 : 0;
    }

    private void AdvanceLeftNativeAnimation(RaftonCharacter rafton)
    {
        if (_behaviour != 4)
        {
            rafton.AdvanceAsNpc(Context.Player);
            return;
        }

        // The script's generic current-command counter is not counter2
        // after movement completes. Sample the live native slot instead.
        rafton.AdvanceDeparture(NpcCharacter.NativeAnimationUpdatesBySpeed(
            rafton.NativeState![0x47], ScriptActorSpeed));
    }

    private void CreateExclamation()
    {
        RaftonCharacter rafton = RequireScriptActor(ActorName);
        if (_exclamation is IRoomEntityLifetime { Finished: false })
        {
            throw new InvalidOperationException(
                "rafton_subid00Script created a second exclamation mark.");
        }

        int y = OracleObjectPosition.HighByte(rafton.Position.Y) + _record.EffectY;
        int x = OracleObjectPosition.HighByte(rafton.Position.X) + _record.EffectX;
        _exclamation = Context.Entities.TryCreateInteractionEntity(
            new ExclamationMarkSpawn(new Vector2(x, y), Duration: _record.EffectFrames,
                Record: _database.CreateExclamationRecord(y, x)));
    }

}


namespace Oracles;

/// <summary>INTERAC_POE $59:$00 and poeScript in present rooms $0:$7c and $2:$2e.</summary>
internal sealed class PoeEvent :
    RoomCutsceneCommandHost, IRoomEntryEvent, ICutsceneCommandHost
{
    private const string ActorName = "Poe";
    private const string VariantBinding = "PoeVariant";
    private readonly RoomEventContext _context;
    private readonly PoeEventDatabase _database = new();
    private readonly PoeEventRecord _record;
    private CutsceneCommandRunner _runner;
    private readonly NpcVisibilityRuleDatabase _visibility = new(AgesGameContent.AssetRoot);
    private NativeEventScriptNpcRoomEntity? _actor;
    private PoeCharacter? _poe;

    public PoeEvent(RoomEventContext context)
    {
        _context = context;
        _record = _database.Record;
        _runner = new CutsceneCommandRunner(this);
    }

    public bool HasState => _runner.Active && _actor is { Finished: false };
    public bool RequiresRoomEventUpdate => false;
    public bool BlocksGameplay => InputControlHeld;
    internal int CurrentCommandIndex =>
        _runner.CurrentCommand?.Source.CommandIndex ?? -1;
    internal int Counter => _runner.Counter;
    internal bool ButtonSensitive => _poe?.ScriptButtonSensitive == true;
    internal bool InputDisabled => InputControlHeld;
    internal PoeEventDatabase Database => _database;

    public bool Matches(int group, OracleRoomData room) =>
        IsOverworldRoom(group, room.Id) || IsTombRoom(group, room.Id);

    public void ReleaseOutgoingActors(int group, OracleRoomData room)
    {
        // setObjectsEnabledTo2 retains the outgoing state-1 Poe while
        // updateInteractions freezes it. Only clearObjectsWithEnabled2 at
        // scroll completion deletes it. Release the room script before the
        // destination event's CancelAll can hide the retained actor.
        if (_context.Entities.ScreenTransitionActive)
            ResetState();
    }

    public void Start(OracleRoomData room) => ResetState();

    internal IRoomEntity CreatePlacedActor(NpcRecord record)
    {
        var poe = new PoeCharacter
        {
            Name = $"Npc_{record.Id:x2}_{record.SubId:x2}_{record.Var03:x2}",
            ZIndex = ObjectDrawPriority.BehindLinkZIndex
        };
        poe.InitializePoe(record, _record);
        // poe.s checks its imported visibility predicates before requesting
        // graphics. Keep every placed slot until that object's first visit.
        bool Selected() => _visibility.ShouldShow(record, _context.Rooms.SaveData, _context.Entities.RuntimeState);
        return new PoeRoomEntity(poe, _context.Entities.RuntimeState, _context.Player,
            () => Selected() ? InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot).Get(record.Id, record.SubId) : null,
            actor =>
            {
                if (!Selected())
                {
                    actor.Delete();
                    return false;
                }
                if (_poe is not null)
                    throw new InvalidOperationException("More than one live INTERAC_POE after state zero.");
                _actor = actor;
                _poe = poe;
                poe.Retired += OnActorRetired;
                poe.InitializeDeferredGraphics();
                poe.SetScriptVisible(true);
                poe.ResetNativeNpcFacingState();
                _runner = new CutsceneCommandRunner(this, poe.NativeState!);
                _runner.Start(_database.Commands);
                for (int update = 0; update < _record.InitialScriptUpdates; update++)
                    AdvanceActor(actor);
                return false;
            },
            AdvanceActor);
    }

    private void AdvanceActor(NativeEventScriptNpcRoomEntity actor)
    {
        if (!ReferenceEquals(actor, _actor) || !_runner.Active) return;
        _runner.AdvanceFrame();
        if (!actor.Finished) ((PoeCharacter)actor.Npc).UpdatePoe(_context.Player);
    }

    public void UpdateFrame() { }

    public bool TryInteractNpc(NpcCharacter npc)
    {
        if (!HasState || !ButtonSensitive || InputControlHeld ||
            _poe?.Disappearing != false || !ReferenceEquals(npc, _poe))
        {
            return false;
        }
        if ((_poe!.PressedAButton & 1) != 0) return false;
        _poe.PressedAButton |= 1;
        return true;
    }

    public void Cancel()
    {
        if (_poe is not null && GodotObject.IsInstanceValid(_poe))
        {
            _poe.SetScriptButtonSensitive(false);
            _actor?.Delete();
        }
        ResetState();
    }

    public override RoomEventContext Context => _context;
    bool ICutsceneCommandHost.HasActorBinding(CutsceneActorId actor) =>
        actor.Value == ActorName;

    bool ICutsceneCommandHost.MemoryEquals(string binding, int value) =>
        ReadScriptMemory(binding) == value;

    int ICutsceneCommandHost.ReadMemory(string binding) =>
        ReadScriptMemory(binding);

    bool ICutsceneCommandHost.TryConsumeActorButton(CutsceneActorId actor)
    {
        var poe = RequirePoe(actor.Value);
        if (poe.PressedAButton == 0) return false;
        poe.PressedAButton = 0;
        return true;
    }

    void ICutsceneCommandHost.ShowText(int textId, string message)
    {
        if (textId is < 0x0b00 or > 0x0b02)
        {
            throw new InvalidOperationException(
                $"poeScript requested unknown TX_{textId:x4}.");
        }
        _context.ShowDialogue(message, sourceTextId: textId);
    }

    void ICutsceneCommandHost.SetActorAnimation(
        string actor,
        int animation,
        string encodedAnimation)
    {
        if (encodedAnimation != _record.Animation(animation))
        {
            throw new InvalidOperationException(
                $"Poe animation ${animation:x2} payload diverged from metadata.");
        }
        RequirePoe(actor).SetScriptAnimation(encodedAnimation);
    }

    public override void InitializeActorCollisionRadii(string actor) =>
        RequirePoe(actor).InitializeCollisionRadii(OracleGame.Ages);

    void ICutsceneCommandHost.SetActorCollisionRadii(
        string actor,
        int radiusY,
        int radiusX)
    {
        if (radiusY != _record.CollisionRadiusY ||
            radiusX != _record.CollisionRadiusX)
        {
            throw new InvalidOperationException(
                $"poeScript initialized unexpected collision radii " +
                $"${radiusY:x2}/${radiusX:x2}.");
        }
        RequirePoe(actor).SetCollisionRadii(radiusY, radiusX);
    }

    public override bool TryRegisterActorButton(string actor, bool replace)
    {
        return RequirePoe(actor).RegisterScriptButton(replace);
    }

    void ICutsceneCommandHost.SetActorButtonSensitive(string actor) =>
        TryRegisterActorButton(actor, replace: false);

    void ICutsceneCommandHost.MoveActorAtSpeed(
        string actor,
        int speed,
        int angle)
    {
        if (speed != _record.Speed100)
        {
            throw new InvalidOperationException(
                $"poeScript requested unexpected movement speed ${speed:x2}.");
        }
        var poe = RequirePoe(actor);
        poe.Position = NativeObjectMovement.ApplySpeed(_context.Entities.RuntimeState,
            OracleObjectPosition.FromPixels(poe.Position), speed, angle).PrecisePosition;
    }

    void ICutsceneCommandHost.SetActorVisible(string actor, bool visible) =>
        RequirePoe(actor).SetScriptVisible(visible);

    void ICutsceneCommandHost.WriteObjectByte(
        string actor,
        int address,
        int value)
    {
        _ = RequirePoe(actor);
        if (address == _record.FlickerAddress &&
            value == _record.FlickerCount)
        {
            _actor!.WriteByte(address, value);
            return;
        }
        if (address == 0x7f && value == 1)
        {
            _actor!.WriteByte(address, value);
            return;
        }
        throw new InvalidOperationException(
            $"poeScript wrote unexpected object byte ${address:x2}=${value:x2}.");
    }

    void ICutsceneCommandHost.PlaySound(int sound)
    {
        if (sound != _record.PoofSound)
        {
            throw new InvalidOperationException(
                $"poeScript requested unexpected sound ${sound:x2}.");
        }
        _context.Sound.PlaySound(sound);
    }

    void ICutsceneCommandHost.OrRoomFlag(int flag)
    {
        if (flag != _record.ProgressFlag)
        {
            throw new InvalidOperationException(
                $"poeScript cannot OR room flag ${flag:x2}.");
        }
        PoeCharacter poe = RequirePoe(ActorName);
        _context.Rooms.SaveData.SetRoomFlag(
            poe.Record.Group, poe.Record.Room, (byte)flag);
    }

    void ICutsceneCommandHost.ScriptEnded()
    {
        if (_poe is not null)
        {
            _poe.SetScriptButtonSensitive(false);
            _actor?.Delete();
        }
    }

    private int ReadScriptMemory(string binding)
    {
        if (binding != VariantBinding || _poe is null)
            throw new InvalidOperationException($"poeScript cannot read '{binding}'.");
        return _poe.Record.Var03;
    }

    private bool IsOverworldRoom(int group, int room) =>
        group == _record.Group && room == _record.Room;

    private bool IsTombRoom(int group, int room) =>
        group == _record.TombGroup && room == _record.TombRoom;

    private PoeCharacter RequirePoe(string actor)
    {
        if (actor != ActorName || _poe is null)
            throw new InvalidOperationException($"Unknown Poe command actor '{actor}'.");
        return _poe;
    }

    private void OnActorRetired(NpcCharacter actor)
    {
        if (ReferenceEquals(actor, _poe)) ResetState();
    }

    private void ResetState()
    {
        ReleaseInputControl();
        if (_poe is not null) _poe.Retired -= OnActorRetired;
        _poe = null;
        _actor = null;
        _runner.Clear();
    }
}

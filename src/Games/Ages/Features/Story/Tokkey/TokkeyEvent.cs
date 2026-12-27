
namespace Oracles;

/// <summary>interactionCode9d, its ROM scripts, and the copied Tokkey dance helper.</summary>
internal sealed class TokkeyEvent : RoomCutsceneCommandHost, IRoomEntryEvent,
    ICutsceneCommandHost, IUpdatesDuringDialogueRoomEvent
{
    private CutsceneCommandRunner _runner;
    private readonly HarpOfAgesEventRecord _song = RoomEventSourceData.Shared.HarpOfAges.Record;
    private readonly List<FloatingMusicNoteRoomEntity> _notes = new();
    private NpcCharacter? _actor;
    private NpcCharacter? _exclamation;
    private bool _exclamationFresh;
    private int _exclamationCounter;
    private bool _buttonSensitive;
    private bool _buttonPressed;
    private Vector2 _precisePosition;
    private int _zFixed;
    private int _speedZ;
    private PlayHarpSongRoomEntity? _songActor;

    internal TokkeyEvent(RoomEventContext context)
    {
        Context = context;
        _runner = new(this);
    }

    public override RoomEventContext Context { get; }
    internal TokkeyDatabase Database { get; } = new();
    public bool HasState => _actor is not null;
    public bool BlocksGameplay => InputControlHeld;
    internal int State { get; private set; }
    internal int Counter => _runner.Counter;
    internal int CommandIndex => _runner.Instruction;
    internal int ZFixed => _zFixed;
    internal int SpeedZ => _speedZ;
    private byte Signal
    {
        get => Context.Entities.RuntimeState.ReadWramByte(AgesWramAddress.wTmpcfc0);
        set => Context.Entities.RuntimeState.SetWramByte(AgesWramAddress.wTmpcfc0, value);
    }

    public bool Matches(int group, OracleRoomData room) =>
        group == Database.Group && room.Id == Database.Room;

    public void Start(OracleRoomData room)
    {
        Cancel();
        var entity = Context.Entities.EntityAdapters<TokkeyRoomEntity>().Single();
        entity.Bind(this);
        _actor = entity.Npc;
        _actor.SetAnimationRate(0);
        _precisePosition = _actor.Position;
        Signal = 0; // parseObjectData clears the room's temporary interaction bytes.
    }

    internal void InitializeActor(TokkeyRoomEntity entity)
    {
        if (!ReferenceEquals(_actor, entity.Npc)) return;
        State = 1;
        _runner = new(this, entity.Npc.NativeState);
        _runner.Start(Database.Commands);
    }

    internal void RetireActor(TokkeyRoomEntity entity)
    {
        if (ReferenceEquals(_actor, entity.Npc)) Cancel();
    }

    internal void UpdateActorSlot()
    {
        if (_actor is null || State == 0 || !Context.Entities.InitializedInteractionUpdatesAllowed || Context.Player.IsUsingHarp)
            return;
        AdvanceActor(_actor);
        if (_actor?.NativeState is { } slot)
        {
            slot[0x44] = State;
            slot.SetWord(0x4e, _zFixed);
            slot.SetWord(0x54, _speedZ);
        }
    }

    private void AdvanceActor(NpcCharacter actor)
    {
        int state = State; // dispatch is selected before script writes Interaction.state.
        if (state == 1)
        {
            if ((Signal & 1) != 0 && Context.Entities.PlayingInstrumentSource() == 1)
            {
                // on the completion update, the parent has restored Link's
                // collisions while wLinkPlayingInstrument still contains $01.
                Player link = Context.Player;
                if (InputControlHeld || link.IsDying || link.GaleActive ||
                    link.ElectricShockActive || !link.OverlapsTimePortalHeight)
                    return;
                int tile = ((int)link.Position.Y & 0xf0) | (((int)link.Position.X >> 4) & 0x0f);
                if (tile != Database.HarpTile)
                {
                    Context.ShowDialogue(Database.WrongPositionText, Database.WrongPositionTextboxPosition);
                    return;
                }
                Vector2 position = actor.Position + new Vector2(16, -8);
                _exclamation = Context.Entities.Spawn<NpcCharacter>(new CutsceneNpcSpawn(
                    Database.Exclamation((int)position.X, (int)position.Y), "TokkeyExclamation"));
                _exclamation.SetAnimationRate(0);
                _exclamation.SetFixedDrawPriority(ObjectDrawPriority.InFrontOfLinkZIndex);
                _exclamationCounter = Database.ExclamationFrames;
                _exclamationFresh = true;
                Context.Sound.PlaySound(SoundId.SndClink);
                _runner.Start(Database.Commands, Database.HeardEntry);
                State = 2;
            }
            else
            {
                UpdateZ(Database.Gravity);
                _runner.AdvanceFrame();
                actor.FaceLinkAndAnimateOneUpdate(Context.Player);
            }
        }
        else
        {
            if (state is 2 or 3 && (Signal & 2) != 0 &&
                (Context.Entities.FrameCounter & Database.NoteMask) == 0)
            {
                bool right = (Context.Entities.NextRandomValue() & 1) != 0;
                if (FloatingMusicNoteRoomEntity.Spawn(Context.Entities,
                    actor.Position + new Vector2(8, -8), !right, zHigh: _zFixed >> 8) is { } note)
                    _notes.Add(note);
            }
            if (state == 2) actor.AdvanceAnimationUpdates(1);
            _runner.AdvanceFrame();
            if (state == 3) actor.AdvanceAnimationUpdates(2);
            bool landed = UpdateZ(state == 3 ? Database.BounceGravity : Database.Gravity);
            if (state == 3 && landed) _speedZ = Database.BounceSpeed;
        }
    }

    public void UpdateFrame() => UpdateDuringDialogueFrame();

    public void UpdateDuringDialogueFrame()
    {
        // $9f/$a0 set Interaction.enabled bit 7; Tokkey and $c5 do not.
        RoomEventResources.UpdateExclamation(ref _exclamation, ref _exclamationFresh, ref _exclamationCounter);
        _notes.RemoveAll(note => note.Finished);
    }

    private bool UpdateZ(int gravity)
    {
        bool landed = OracleObjectMath.UpdateSpeedZ(ref _zFixed, ref _speedZ, gravity);
        _actor!.SetScriptDrawOffset(new Vector2(0, _zFixed >> 8));
        return landed;
    }

    public bool TryInteractNpc(NpcCharacter npc)
    {
        if (!HasState || !_buttonSensitive || InputControlHeld || !ReferenceEquals(npc, _actor)) return false;
        _buttonPressed = true;
        return true;
    }

    public void Cancel()
    {
        ReleaseInputControl();
        if (_songActor is { } song)
        {
            if (!song.Finished)
            {
                song.ReleaseNativeInteractionSlot();
                Context.Player.EndHarpPose();
            }
            Context.Player.CancelOwnedNativeState08(song);
        }
        _songActor = null;
        RoomEventResources.RetireExclamation(ref _exclamation, ref _exclamationFresh, ref _exclamationCounter);
        foreach (var note in _notes)
        {
            if (note.Finished) continue;
            note.ReleaseNativeInteractionSlot();
            if (note.Node is NpcCharacter actor && GodotObject.IsInstanceValid(actor)) actor.SetActive(false);
        }
        _notes.Clear();
        _actor?.SetScriptButtonSensitive(false);
        _actor = null;
        _buttonSensitive = _buttonPressed = false;
        _zFixed = _speedZ = 0;
        State = 0;
        _runner.Clear();
    }

    public override bool HasActorBinding(CutsceneActorId actor) => actor.Value == "Tokkey";
    public override bool TryConsumeActorButton(CutsceneActorId actor)
    {
        bool pressed = _buttonPressed;
        _buttonPressed = false;
        return pressed;
    }
    public override void SetActorButtonSensitive(string actor)
    {
        _buttonSensitive = true;
        _actor!.SetScriptButtonSensitive(true);
    }
    public override void InitializeActorCollisionRadii(string actor) =>
        _actor!.InitializeCollisionRadii();

    public override void SetActorCollisionRadii(string actor, int radiusY, int radiusX) =>
        _actor!.SetCollisionRadii(radiusY, radiusX);
    public override bool RoomFlagSet(int flag) => Context.Rooms.SaveData.HasRoomFlag(Database.Group, Database.Room, (byte)flag);
    public override void OrRoomFlag(int flag) => Context.Rooms.SaveData.SetRoomFlag(Database.Group, Database.Room, (byte)flag);
    public override void SetDisabledObjects(int value)
    {
        if (value != 0x91) throw UnsupportedCommand($"set disabled objects ${value:x2}");
        base.SetDisabledObjects(value);
    }
    public override void ShowText(int textId, string message, int? textboxPosition) =>
        Context.ShowDialogue(message, textboxPosition);
    public override void SetActorAnimation(string actor, int animation, string encodedAnimation) => _actor!.SetScriptAnimation(encodedAnimation);
    public override void SetActorMovementAnimation(string actor, int angle, string encodedAnimation) => _actor!.SetScriptAnimation(encodedAnimation);
    public override void MoveActorAtSpeed(string actor, int speed, int angle)
    {
        NativeObjectMovement.ApplySpeed(Context.Entities.RuntimeState, ref _precisePosition, speed, angle);
        _actor!.Position = _precisePosition;
    }
    public override void SetMusic(int music)
    {
        if (music == 0xff) Context.Sound.PlayRoomMusic(Database.Group, Database.Room);
        else Context.Sound.PlaySound(music);
    }
    public override bool GateOpen(string gate) => gate == "SongFinished"
        ? (Signal & 0x80) != 0 : throw UnsupportedCommand($"read gate {gate}");
    public override void RunNativeHandler(string handler)
    {
        switch (handler)
        {
            case "LoadText:2c01": case "LoadText:2c04": break; // payload is bound in the expanded genericNpcScript.
            case "Xor:0": Signal ^= 1; break;
            case "Xor:1": Signal ^= 2; break;
            case "State:01": State = 1; break;
            case "State:02": State = 2; break;
            case "State:03": State = 3; break;
            case "State:04": State = 4; break;
            case "tokkey_jump": _speedZ = Database.JumpSpeed; break;
            case "tokkey_centerLinkOnTile":
                // centerCoordinatesOnTile clears both low bytes; publish the
                // authoritative 8.8 coordinates, not only the rendered node.
                Vector2 link = Context.Player.PrecisePosition;
                Context.Player.SetScriptedPosition(new Vector2(((int)link.X & 0xf0) | 8,
                    ((int)link.Y & 0xf0) | 8));
                Context.Player.Face(Vector2I.Right);
                break;
            case "tokkey_makeLinkPlayTuneOfCurrents":
                _songActor = Context.Entities.TryAllocateInteraction(() =>
                    new PlayHarpSongRoomEntity(Context, 1, _song));
                break;
            default: throw UnsupportedCommand($"run native {handler}");
        }
    }

}

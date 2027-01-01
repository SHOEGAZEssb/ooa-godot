
namespace Oracles;

/// <summary>
/// Owns the possessed-Impa encounter, its preceding room-edge prompt, and the
/// following-Link behavior that persists across scrolling room transitions.
/// </summary>
internal sealed class ImpaIntroEvent :
    RoomCutsceneCommandHost,
    IRoomEntryEvent,
    ICutsceneCommandHost,
    IExternalNativeLinkHandler
{

    private readonly RoomEventContext _context;
    private readonly ImpaIntroEventDatabase _database = RoomEventSourceData.Shared.Impa;
    private readonly ImpaIntroEventRecord _record;
    private readonly ImpaHelpEventRecord _helpRecord;
    private readonly ImpaStoneEventRecord _stoneRecord;
    private readonly CutsceneCommandRunner _encounterRunner;
    private readonly CutsceneCommandRunner _helpRunner;
    private readonly CutsceneCommandRunner _stonePrePushRunner;
    private readonly CutsceneCommandRunner _stonePostPushRunner;
    private readonly List<FakeOctorokState> _fakeOctoroks = new();
    private readonly LinkWalkPath _linkPath = new();
    private OracleRoomData? _followRoom;
    private ImpaIntroEventStage _stage;
    private HelpStage _helpStage;
    private NativeLogicOnlyRoomEntity? _helpInteraction;
    private readonly NativeScriptInputControl _helpInput;
    private StoneStage _stoneStage;
    private Vector2 _precisePosition;
    private int _counter;
    private int _stoneLinkSubstate = -1;
    private int _jumpZFixed;
    private int _jumpSpeedZ;
    private int _encounterSignal;
    private int _stoneSignal;
    private bool _resetFollowerAfterScroll;
    private bool _linkMovesXFirst;
    private bool _stoneLinkInitializationPending;
    private bool _pushedRight;
    private readonly NpcInteractionCommandHost _waitingNpc;
    // $31:$00 owns the reserved and always-update bits independently of
    // wFollowingLinkObject. Clearing the global follower does not clear them.
    private int _nativeActorEnabled = 1;
    private bool _followingLinkObjectActive;
    private int _followerSlot = -1;
    private Vector2I _followerScrollDirection;
    private Vector2I _followerAnimationPosition;
    private Vector2I _followerDirection, _followerAnimationDirection;
    private Vector2 _followerPresentationOffset;
    private string? _pendingPossessionAnimation;
    internal Action<NpcCharacter>? PossessionSlotVisit { get; set; }

    public ImpaIntroEvent(RoomEventContext context)
    {
        _context = context;
        _record = _database.Record;
        _helpRecord = _database.HelpRecord;
        _stoneRecord = _database.StoneRecord;
        _encounterRunner = new CutsceneCommandRunner(this);
        _helpRunner = new CutsceneCommandRunner(this);
        _helpInput = new(context.Entities.RuntimeState);
        _stonePrePushRunner = new CutsceneCommandRunner(this);
        _stonePostPushRunner = new CutsceneCommandRunner(this);
        _waitingNpc = new("Impa", context.Rooms, context.Entities, context.Dialogue, _database.StoneWaitingCommands);
        _context.Transitions.ScrollingTransitionFinished += OnScrollingTransitionFinished;
    }

    public bool HasState => _stage != ImpaIntroEventStage.None || _encounterRunner.Active ||
        _helpStage != HelpStage.None || _helpRunner.Active ||
        _stonePrePushRunner.Active || _stonePostPushRunner.Active || StoneNeedsUpdates;
    public bool BlocksGameplay =>
        _encounterRunner.Active || _stage is not (ImpaIntroEventStage.None or ImpaIntroEventStage.Following) ||
        _helpStage is HelpStage.Script or HelpStage.SimulatedInput ||
        _stonePrePushRunner.Active || _stonePostPushRunner.Active || StoneBlocksGameplay;
    internal bool Following => _stage == ImpaIntroEventStage.Following;
    internal bool HelpWaitingAtEdge => _helpStage == HelpStage.WaitingAtEdge;
    internal bool HelpSimulatedInputActive => _helpStage == HelpStage.SimulatedInput;
    public bool DisablesLink => _helpInput.LinkDisabled;
    public bool MenusDisabled => _helpStage is HelpStage.Script or HelpStage.SimulatedInput;
    internal bool FollowingSlotActive => _followingLinkObjectActive;
    // The following handler uses these live path and animation-cache
    // values. Direction advances in the shared path tail, while the
    // retained animation direction and Y/X are sampled by Impa's visitor.
    internal (int Direction, int Y, int X, int AnimationDirection)? NativeFollowerAnimationState =>
        _followingLinkObjectActive ? (OracleObjectMath.StrictCardinalDirectionIndex(_followerDirection),
            _followerAnimationPosition.Y, _followerAnimationPosition.X,
            OracleObjectMath.StrictCardinalDirectionIndex(_followerAnimationDirection)) : null;
    internal bool CanTransferFollowing =>
        _followingLinkObjectActive &&
        NativeObjectEnabledState.IsRetained(_nativeActorEnabled) &&
        _context.Transitions.ScrollActive &&
        _followRoom is not null &&
        Actor is not null;
    internal int Counter => _stage == ImpaIntroEventStage.WaitingForScript
        ? _encounterRunner.Counter
        : _helpRunner.Active ? _helpRunner.Counter
        : _stonePrePushRunner.Active ? _stonePrePushRunner.Counter
        : _stonePostPushRunner.Active ? _stonePostPushRunner.Counter
        : _counter;
    // linkCutscene1 owns a separate physical countdown from Impa's
    // interaction script. These stages are the actual movement dispatcher,
    // not the actor's script command index or the displayed pose.
    internal (int Substate, int Counter)? NativeEncounterLinkMotion => _stage switch
    {
        ImpaIntroEventStage.LinkInitialWait => (0, _counter),
        ImpaIntroEventStage.LinkHorizontal => (1, _counter),
        ImpaIntroEventStage.LinkCenterWait => (2, _counter),
        ImpaIntroEventStage.LinkApproach => (3, _counter),
        ImpaIntroEventStage.WaitingForScript => (4, _counter),
        _ => null
    };

    // linkCutscene2's state0 publishes angle then waits for Impa's signal.
    // During that wait, _counter belongs to Impa herself, not Link. Link's
    // real counter1 is first assigned at the end of his first movement axis.
    internal (int Substate, int? Counter, bool SpeedKnown)? NativeStonePositioningMotion =>
        _stoneLinkInitializationPending ? null : _stoneStage switch
        {
            StoneStage.SpotJumpHold or StoneStage.SpotJumpAir or StoneStage.FirstLandingWait or
                StoneStage.FirstText or StoneStage.FirstTextPost or StoneStage.ApproachStone or
                StoneStage.AtStoneWait or StoneStage.SecondJumpHold or StoneStage.SecondJumpAir or
                StoneStage.SecondLandingWait or StoneStage.SignText or StoneStage.SignTextPost or
                StoneStage.LinkSelect => (0, null, false),
            StoneStage.LinkFirstAxis => (_linkMovesXFirst ? 1 : 4, null, true),
            StoneStage.LinkAxisWait => (_linkMovesXFirst ? 2 : 5, _counter, true),
            StoneStage.LinkSecondAxis => (_linkMovesXFirst ? 3 : 6, _counter, true),
            StoneStage.LinkTargetWait => (7, _counter, true),
            StoneStage.PrePushScript => (8, _counter, true),
            _ => null
        };

    // linkCutscene6's own dispatcher retains 0/1/2 while the separate
    // interaction moves the stone and publishes signal $07. It has no
    // Link-owned countdown; its angle and speed are the actual push motion.
    internal int? NativeStonePushSubstate => _stoneStage is StoneStage.PushStarted or StoneStage.PostPushScript &&
        _stoneLinkSubstate is >= 0 and <= 2 ? _stoneLinkSubstate : null;

    bool IExternalNativeLinkHandler.RetainsWallsDuringHandoff => true;

    ExternalNativeLinkDispatch? IExternalNativeLinkHandler.ObserveNativeDispatch(int subtype, int overrideRequest)
    {
        if (overrideRequest != 0) return null;
        var link = _context.Player;
        return subtype switch
        {
            1 when NativeEncounterLinkMotion is { } encounter => new(1, encounter.Substate, encounter.Counter, true,
                encounter.Substate >= 1 ? link.NativePlanarAngle : null, encounter.Substate >= 1 ? link.NativePlanarSpeed : null),
            2 when NativeStonePositioningMotion is { } stone => new(1, stone.Substate, stone.Counter, true,
                link.NativePlanarAngle, stone.SpeedKnown ? link.NativePlanarSpeed : null),
            6 when NativeStonePushSubstate is int push => new(1, push, OwnsPlanarMotion: true,
                Angle: link.NativePlanarAngle, Speed: link.NativePlanarSpeed),
            _ => null
        };
    }

    internal int EncounterCommandIndex =>
        _encounterRunner.CurrentCommand?.Source.CommandIndex ?? -1;
    internal int StonePushCounter => StonePlacement?.PushCounter ?? 0;
    internal int StoneMoveCounter => StonePlacement?.MoveCounter ?? 0;
    internal bool WaitingNpcInitialized =>
        _stoneStage == StoneStage.WaitingForPush && Actor?.ScriptButtonSensitive == true;

    internal bool TryTalkWhileWaiting(NpcInteractionTarget target, Player player) =>
        WaitingNpcInitialized && _waitingNpc.QueueObjectInteraction(target, player);
    internal StoneStage CurrentStoneStage => _stoneStage;
    internal ImpaIntroEventDatabase Database => _database;
    private NpcCharacter? _actor;
    internal NpcCharacter? Actor
    {
        get => _actor;
        set
        {
            if (ReferenceEquals(_actor, value)) return;
            _actor = value;
            _nativeActorEnabled = 1;
            _precisePosition = value?.Position ?? Vector2.Zero;
            _jumpZFixed = 0;
        }
    }
    internal int NativeActorEnabled(IRoomEntity adapter) =>
        (_nativeActorEnabled & 3) == 1 && _context.Entities.IsOutgoingEntity(adapter)
            ? (_nativeActorEnabled & ~3) | 2 : _nativeActorEnabled;
    internal TriforceStonePlacedRoomEntity? StonePlacement { get; private set; }
    internal NpcCharacter? StoneActor => StonePlacement?.Npc;
    internal IReadOnlyList<NpcCharacter> FakeOctoroks
    {
        get
        {
            var actors = new List<NpcCharacter>(_fakeOctoroks.Count);
            foreach (FakeOctorokState state in _fakeOctoroks)
                actors.Add(state.Actor);
            return actors;
        }
    }

    public bool MatchesEncounter(int group, OracleRoomData room) =>
        group == _record.Group && room.Id == _record.Room;

    public bool Matches(int group, OracleRoomData room) =>
        MatchesEncounter(group, room) || MatchesHelp(group, room) || MatchesStone(group, room);

    public void Start(OracleRoomData room)
    {
        int group = _context.Rooms.ActiveGroup;
        if (MatchesEncounter(group, room))
            StartEncounter(room);
        else if (MatchesHelp(group, room))
            StartHelp();
        else if (MatchesStone(group, room))
            StartStoneRoom();
    }

    internal bool TryTransferToRoom(int group, OracleRoomData room)
    {
        if (!CanTransferFollowing)
            return false;
        SuppressPlacedActorIfCompleted(group, room);
        TransferFollowingActor(room);
        if (MatchesStone(group, room))
            StartStoneRoom();
        else
            LeaveStoneRoom();
        return true;
    }

    public bool MatchesHelp(int group, OracleRoomData room) =>
        group == _helpRecord.Group && room.Id == _helpRecord.Room;

    public bool MatchesStone(int group, OracleRoomData room) =>
        group == _stoneRecord.Actor.Group && room.Id == _stoneRecord.Actor.Room;

    internal NativeLogicOnlyRoomEntity CreateHelpInteraction(OracleRoomData room, Vector2 position, int var03) =>
        new HelpInteraction(this, NpcCharacter.CreateLogicOnly(room.Group, room.Id,
            _helpRecord.InteractionId, _helpRecord.SubId, position, room.AssetRoot, var03));

    private sealed class HelpInteraction(ImpaIntroEvent owner, NpcCharacter npc)
        : NativeLogicOnlyRoomEntity(npc, owner._context.Entities.RuntimeState, owner._context.Player)
    {
        public override bool UpdatesDuringDialogue => NativeInitializationPending;

        protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
        {
            if (owner._context.Rooms.SaveData.HasRoomFlag(owner._helpRecord.Group,
                owner._helpRecord.Room, (byte)owner._helpRecord.RoomFlag))
            {
                Delete();
                return false;
            }
            // miscellaneous1.s: state zero falls through to the edge predicate.
            return true;
        }

        protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
        {
            if (ReferenceEquals(owner._helpInteraction, this))
                owner.AdvanceHelpInteraction(Input.OriginalUpdateActive
                    ? (Input.PhysicalGameKeyMask & 0x40) != 0
                    : Input.IsActionPressed("move_up"));
            return true;
        }
    }

    public void StartHelp()
    {
        _helpRunner.Clear();
        _helpInput.Cancel();
        if (_context.Rooms.SaveData.HasRoomFlag(
            _helpRecord.Group,
            _helpRecord.Room,
            (byte)_helpRecord.RoomFlag))
        {
            return;
        }
        _helpInteraction = _context.Entities.EntityAdapters<NativeLogicOnlyRoomEntity>().SingleOrDefault(entity =>
            entity.Npc.Record.Id == _helpRecord.InteractionId && entity.Npc.Record.SubId == _helpRecord.SubId);
        if (_helpInteraction is null) return; // the original controller cannot run without an allocated slot.
        _helpStage = HelpStage.WaitingAtEdge;
        _counter = 0;
    }

    public void StartEncounter(OracleRoomData room)
    {
        _encounterRunner.Clear();
        _encounterSignal = 0;
        Actor = _context.Entities.Entities<NpcCharacter>().Find(npc =>
            npc.Record.Id == _record.InteractionId && npc.Record.SubId == _record.SubId);
        if (Actor is null)
        {
            // a full placed stream never allocates $31:$00, so it has no
            // native visit from which to start the encounter.
            if (_context.Entities.InteractionSlotAvailable)
                throw new InvalidOperationException("mainData.s:group0Map6aObjectData lost its placed $31:$00 without interaction-pool pressure.");
            _stage = ImpaIntroEventStage.None;
            return;
        }

        if (_context.Rooms.SaveData.HasRoomFlag(
            _record.Group, _record.Room, (byte)_record.RoomFlag))
        {
            Actor.SetActive(false);
            return;
        }

        // initializeRoom parses placements after updateAllObjects. The
        // interaction's state 0 runs in the following object pass, including
        // while the destination room is scrolling onto the screen.
        _followRoom = room;
        _stage = ImpaIntroEventStage.InteractionInitialize;
        _counter = 0;
        Actor.SetScriptVisible(false);
    }

    internal void InitializeEncounterInteraction()
    {
        if (_stage != ImpaIntroEventStage.InteractionInitialize)
            return;
        _precisePosition = Actor!.Position;
        // interactionCode31 state0 publishes c2; substate0 only animates
        // and runs its script, so no relative-priority recalculation yet.
        Actor.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(0xc2), withTerrainEffects: true);
        Actor.SetScriptVisible(true);
        Actor.SetSourceOamFlags(7); // impaInCutscene.s @init0 loads PALH_97 into OBJ7.
        Actor.SetSpritePalette(_database.PossessedPalette);
        Actor.SetDirectionalAnimations(
            _record.UpAnimation,
            _record.RightAnimation,
            _record.DownAnimation,
            _record.LeftAnimation);
        _fakeOctoroks.Clear();
        foreach (FakeOctorokRecord record in _database.Octoroks)
        {
            // parseGivenObjectData checks allocation before advancing to the next entry.
            // Later slots initialize themselves in the same live interaction pass.
            var child = _context.Entities.TryCreateInteractionEntity(new CutsceneNpcSpawn(
                record.ToNpcRecord(_record.Group, _record.Room),
                $"FakeOctorok_{record.Index}", GraphicsHeader: _database.OctorokGraphicsHeader,
                InitialAnimation: record.InitialAnimation, FixedVisibleFlags: 0x82,
                Observation: npc => new(1, _fakeOctoroks.Find(state => ReferenceEquals(state.Actor, npc))?.Position
                    ?? OracleObjectPosition.FromPixels(npc.Position), true)));
            if (child is null) continue;
            var actor = (NpcCharacter)child.Node;
            _fakeOctoroks.Add(new FakeOctorokState(record, actor));
        }

        _stage = ImpaIntroEventStage.LinkInitialize;
        _counter = 0;
        _context.Player.BeginCutsceneControl(owner: this);
        _context.Player.RequestExternalNativeLinkId(this, SpecialObjectId.LinkCutscene, 1);
        _encounterRunner.Start(_database.EncounterCommands);

    }

    internal TriforceStonePlacedRoomEntity CreateStonePlacement(OracleRoomData room, NativeObjectPool pool,
        int id, int subId, Vector2 position)
    {
        ImpaStoneActorRecord stone = _stoneRecord.Actor;
        var actor = NpcCharacter.CreateFromRecord(stone.ToNpcRecord((int)position.Y, (int)position.X), room.AssetRoot);
        actor.Name = pool == NativeObjectPool.Part ? "MovedTriforceStone" : "TriforceStone";
        actor.SetSourceGrayscaleInverted(stone.SourceGrayscaleInverted);
        actor.SetSpritePalette(_database.StonePalette);
        actor.SetScriptAnimation(stone.Animation);
        actor.SetCollisionRadii(stone.CollisionRadiusY, stone.CollisionRadiusX);
        actor.SetFixedDrawPriority(ObjectDrawPriority.FixedLowPriorityZIndex);
        actor.SetScriptVisible(false);
        return new(actor, pool, id, subId, stone, _stoneRecord.Timing.PushHoldFrames,
            () => _context.Rooms.SaveData.GetRoomFlags(stone.Group, stone.Room), ApplyMovedStoneTile);
    }

    public void StartStoneRoom()
    {
        _stonePrePushRunner.Clear();
        _stonePostPushRunner.Clear();
        _stoneSignal = 0;
        _stoneLinkInitializationPending = false;
        ImpaStoneActorRecord stone = _stoneRecord.Actor;
        byte roomFlags = _context.Rooms.SaveData.GetRoomFlags(stone.Group, stone.Room);
        bool moved = (roomFlags & (stone.LeftRoomFlag | stone.RightRoomFlag)) != 0;
        RestoreStoneTiles();
        // Both actual objects were placed by the imported native stream. Bind
        // the surviving form without inventing a second interaction slot.
        StonePlacement = _context.Entities.EntityAdapters<TriforceStonePlacedRoomEntity>()
            .SingleOrDefault(entity => entity.Survives);
        if (StoneActor is null)
        {
            _stoneStage = StoneStage.Inert;
            return;
        }
        _stoneLinkSubstate = -1;
        _waitingNpc.Cancel();
        _stoneStage = moved
            ? StoneStage.Moved
            : Following ? StoneStage.WaitingForApproach : StoneStage.Inert;
    }

    public void LeaveStoneRoom()
    {
        _stoneLinkInitializationPending = false;
        _stonePrePushRunner.Clear();
        _stonePostPushRunner.Clear();
        _stoneSignal = 0;
        StonePlacement = null;
        _stoneStage = StoneStage.None;
        _waitingNpc.Cancel();
    }

    public void UpdateFrame()
    {
        if (_stage != ImpaIntroEventStage.None || _encounterRunner.Active)
            UpdateEncounterFrame();

    }

    private void TransferFollowingActor(OracleRoomData room)
    {
        NpcCharacter outgoing = Actor!;
        Vector2 offset = _context.Transitions.ScrollDirection == Vector2I.Up
            ? new Vector2(0, _followRoom!.Height)
            : _context.Transitions.ScrollDirection == Vector2I.Right
                ? new Vector2(-_followRoom!.Width, 0)
                : _context.Transitions.ScrollDirection == Vector2I.Down
                    ? new Vector2(0, -_followRoom!.Height)
                    : new Vector2(_followRoom!.Width, 0);

        // objectSetReservedBit1 keeps the original allocation and animation cursor.
        // Move the existing node into the destination list; never append a copy.
        _context.Entities.TransferRetainedNpc(outgoing, offset);
        // The native path and follower bytes stay in outgoing coordinates
        // until resetFollowingLinkObjectPosition at scroll completion. Only
        // the retained node is projected into the destination render list.
        _followerPresentationOffset = offset;
        _resetFollowerAfterScroll = true;
        _followerScrollDirection = _context.Transitions.ScrollDirection;
        _followRoom = room;
    }

    public void SuppressPlacedActorIfCompleted(int group, OracleRoomData room)
    {
        if (!MatchesEncounter(group, room) ||
            !_context.Rooms.SaveData.HasRoomFlag(
                _record.Group, _record.Room, (byte)_record.RoomFlag))
        {
            return;
        }
        _context.DeactivateNpcs(_record.InteractionId, _record.SubId);
    }

    internal Vector2 PreciseActorPosition => _precisePosition;
    internal int NativeActorZFixed => _jumpZFixed;

    internal void BeginPossessionAnimation(string animation) =>
        _pendingPossessionAnimation = animation;

    internal void AdvancePossessionAnimationAdmission(NpcCharacter actor)
    {
        if (!ReferenceEquals(Actor, actor)) return;
        if (_pendingPossessionAnimation is not null)
        {
            // impaSubid0 $0d installs the reveal script; its first setanimation
            // belongs to the next physical $0e interaction visit.
            actor.SetScriptAnimation(_pendingPossessionAnimation);
            actor.SetAnimationRate(1);
            _pendingPossessionAnimation = null;
        }
        PossessionSlotVisit?.Invoke(actor);
    }

    internal void SetCutsceneActorPosition(Vector2 position)
    {
        _precisePosition = position;
        if (Actor is not null) Actor.Position = position;
    }

    public void StopFollowing()
    {
        _stoneLinkInitializationPending = false;
        _waitingNpc.Cancel();
        if (_stage == ImpaIntroEventStage.Following)
            _stage = ImpaIntroEventStage.None;
        ClearFollowingSlot();
        _stonePrePushRunner.Clear();
        _stonePostPushRunner.Clear();
        _stoneSignal = 0;
        _stoneStage = StoneStage.None;
    }

    public void Cancel()
    {
        _stoneLinkInitializationPending = false;
        foreach (FakeOctorokState state in _fakeOctoroks)
            if (GodotObject.IsInstanceValid(state.Actor)) state.Actor.SetActive(false);
        _fakeOctoroks.Clear();
        ClearFollowingSlot();
        Actor = null;
        StonePlacement = null;
        _followRoom = null;
        _resetFollowerAfterScroll = false;
        _followerPresentationOffset = Vector2.Zero;
        _pendingPossessionAnimation = null;
        _encounterRunner.Clear();
        _helpRunner.Clear();
        _stonePrePushRunner.Clear();
        _stonePostPushRunner.Clear();
        _encounterSignal = 0;
        _stoneSignal = 0;
        _stage = ImpaIntroEventStage.None;
        _helpStage = HelpStage.None;
        _helpInteraction = null;
        _helpInput.Cancel();
        _stoneStage = StoneStage.None;
        _waitingNpc.Cancel();
        // staged event registration precedes Player.Initialize.
        _context.Entities.RuntimeState.SetField("wForceLinkPushAnimation", 0);
        if (_context.Player.IsCutsceneControlOwner(this)) _context.Player.SetCutsceneSpriteFrame(null);
        _context.Player.ClearExternalNativeLinkIdentity(this);
        _context.Player.EndCutsceneControl(this);
    }

    private void UpdateEncounterFrame()
    {
        if (_stage is ImpaIntroEventStage.InteractionInitialize or ImpaIntroEventStage.LinkInitialize)
            return;
        EnsureImpaMusicOverride();
        // Link's special-object pass precedes these interaction slots.
        _encounterRunner.AdvanceFrame();
        UpdateFakeOctoroks();
        if (_stage == ImpaIntroEventStage.Following)
        {
            bool directionalInput =
                Input.IsActionPressed("move_up") || Input.IsActionPressed("move_right") ||
                Input.IsActionPressed("move_down") || Input.IsActionPressed("move_left");
            UpdateStoneFrame(directionalInput, Input.IsActionPressed("move_down"),
                Input.IsActionPressed("move_right"));
        }
    }

    public void UpdateSpecialObjectFrame()
    {
        _context.Player.ConsumeExternalNativeLinkId();
        if (_helpStage == HelpStage.SimulatedInput)
            AdvanceHelpSimulatedInput();
        // LINK_STATE_08 dispatches before the normal-Link scroll gate.
        // Its counter continues while initialized room interactions freeze.
        if (_stage == ImpaIntroEventStage.Following)
        {
            AdvanceStoneLinkPositioning();
            if (_stoneStage == StoneStage.PushStarted || _stonePostPushRunner.Active)
            {
                AdvanceStoneLink();
            }
        }
        switch (_stage)
        {
            case ImpaIntroEventStage.LinkInitialize:
                _context.Player.InitializeNativeCutsceneAppearance();
                _context.Player.Face(Vector2I.Up);
                _context.Player.SetNativeCutsceneAnimation(0);
                BeginWait(ImpaIntroEventStage.LinkInitialWait, _record.LinkWaitFrames);
                // linkCutscene1 state 0 falls through state 1/substate 0.
                goto case ImpaIntroEventStage.LinkInitialWait;
            case ImpaIntroEventStage.LinkInitialWait:
                if (CountDown())
                {
                    _stage = ImpaIntroEventStage.LinkHorizontal;
                    int x = OracleObjectPosition.HighByte(_context.Player.PrecisePosition.X);
                    // linkCutscene1 substate0 publishes speed and angle
                    // before the first movement visit; direction stays $00.
                    int angle = x == _record.TargetX ? ObjectAngle.Up :
                        x < _record.TargetX ? ObjectAngle.Right : ObjectAngle.Left;
                    _context.Player.SetNativeCutsceneSpeed(_record.LinkSpeed);
                    SetEncounterLinkAngle(angle);
                    _context.Player.SetNativeCutsceneAnimation(angle >> 3);
                }
                break;
            case ImpaIntroEventStage.LinkHorizontal:
                if (OracleObjectPosition.HighByte(_context.Player.PrecisePosition.X) == _record.TargetX)
                {
                    BeginWait(ImpaIntroEventStage.LinkCenterWait, _record.CenterWaitFrames);
                    break;
                }
                EnsureObjectSpeed(_record.LinkSpeed, 0x28, "Link's room 0:6a approach");
                _context.Player.AdvanceNativeCutsceneMovement(_record.LinkSpeed,
                    _context.Player.NativePlanarAngle);
                _context.Player.AnimateNativeCutsceneAnimation();
                break;
            case ImpaIntroEventStage.LinkCenterWait:
                if (CountDown())
                {
                    _counter = _record.ApproachFrames;
                    SetEncounterLinkAngle(ObjectAngle.Up);
                    _context.Player.SetNativeCutsceneAnimation(0);
                    _stage = ImpaIntroEventStage.LinkApproach;
                }
                break;
            case ImpaIntroEventStage.LinkApproach:
                EnsureObjectSpeed(_record.LinkSpeed, 0x28, "Link's room 0:6a approach");
                _context.Player.AnimateNativeCutsceneAnimation();
                _context.Player.AdvanceNativeCutsceneMovement(_record.LinkSpeed,ObjectAngle.Up);
                _counter--;
                if (_counter == 0)
                {
                    // later interaction slots observe cfd0=$01 in this pass.
                    _encounterSignal = 0x01;
                    _context.Sound.PlaySound(SoundId.SndClink);
                    _stage = ImpaIntroEventStage.WaitingForScript;
                }
                break;
            case ImpaIntroEventStage.WaitingForScript:
                break;
        }
    }

    private void SetEncounterLinkAngle(int angle)
    {
        _context.Player.SetNativeCutsceneAngle(angle, updateFacing: false);
        _context.Entities.RuntimeState.SetWramByte(0xd009,(byte)angle);
        _context.Entities.RuntimeState.SetWramByte(0xd010,(byte)_record.LinkSpeed);
    }

    internal void UpdateStoneFrame(
        bool pushing,
        bool downPressed = false,
        bool rightPressed = false)
    {
        ImpaStoneActorRecord stone = _stoneRecord.Actor;
        ImpaStoneTimingRecord timing = _stoneRecord.Timing;

        // INTERAC_TRIFORCE_STONE calls objectPreventLinkFromPassing at the
        // start of substates 0 and 1. Once movement finishes, collision $0f
        // in the destination tile replaces the interaction-side resolver.
        if (StoneActor is not null && StoneMoveCounter == 0 &&
            (_context.Rooms.SaveData.GetRoomFlags(stone.Group, stone.Room) &
                (stone.LeftRoomFlag | stone.RightRoomFlag)) == 0)
        {
            PreventLinkFromPassing(
                StoneActor, stone.CollisionRadiusY, stone.CollisionRadiusX);
        }

        if (_stoneStage is StoneStage.None or StoneStage.Inert or StoneStage.Moved)
        {
            return;
        }

        bool prePushScriptWasActive = _stonePrePushRunner.Active;
        if (prePushScriptWasActive)
        {
            _stonePrePushRunner.AdvanceFrame();
            // a completed script returns carry to native substate $0a, which
            // installs rungenericnpc but does not execute substate $0b until
            // the next interaction update.
            if (!_stonePrePushRunner.Active)
                return;
        }

        bool postPushScriptWasActive = _stonePostPushRunner.Active;
        if (postPushScriptWasActive)
        {
            _stonePostPushRunner.AdvanceFrame();
            // scriptend returns carry to native substate $0c, which restores
            // Link and following immediately without dispatching another
            // stone-event stage in this update.
            if (!_stonePostPushRunner.Active)
                return;
        }

        // Impa's retained interaction precedes the stone. Their movements
        // share scratch, so the later stone must be the last eligible writer.
        if (StoneMoveCounter > 0 && _stoneStage != StoneStage.PushStarted)
            AdvanceStoneMovement();

        switch (_stoneStage)
        {
            case StoneStage.WaitingForApproach:
                if (_context.Player.Position.Y >= stone.ApproachY ||
                    _context.Player.Position.X >= stone.ApproachX)
                {
                    return;
                }
                BeginStoneReaction();
                break;
            case StoneStage.SpotJumpHold:
                if (CountDown())
                {
                    // impaAnimateAndDecCounter1 returns immediately at zero;
                    // airborne updates apply gravity without animating.
                    Actor!.SetAnimationRate(0);
                    _stoneStage = StoneStage.SpotJumpAir;
                }
                break;
            case StoneStage.SpotJumpAir:
                if (AdvanceImpaJump())
                {
                    Actor!.SetAnimationRate(1);
                    _counter = timing.FirstLandingWait;
                    _stoneStage = StoneStage.FirstLandingWait;
                }
                break;
            case StoneStage.FirstLandingWait:
                if (ImpaWaitCounterElapsed())
                {
                    _counter = timing.FirstTextPostFrames;
                    _context.ShowDialogue(_stoneRecord.Texts.First.Message, sourceTextId: _stoneRecord.Texts.First.Id);
                    _stoneStage = StoneStage.FirstText;
                }
                break;
            case StoneStage.FirstText:
                if (_context.DialogueOpen) break;
                _stoneStage = StoneStage.FirstTextPost;
                // interactionDecCounter1IfTextNotActive decrements on the first unblocked visit.
                goto case StoneStage.FirstTextPost;
            case StoneStage.FirstTextPost:
                if (CountDown())
                {
                    Actor!.SetAnimationRate(3.0f);
                    _stoneStage = StoneStage.ApproachStone;
                }
                break;
            case StoneStage.ApproachStone:
                AdvanceImpaTowardStone();
                break;
            case StoneStage.AtStoneWait:
                if (ImpaWaitCounterElapsed())
                {
                    _counter = timing.SecondHoldFrames;
                    _jumpZFixed = 0;
                    _jumpSpeedZ = timing.SecondJumpSpeedZ;
                    Actor!.SetAnimationRate(1);
                    _stoneStage = StoneStage.SecondJumpHold;
                }
                break;
            case StoneStage.SecondJumpHold:
                if (CountDown())
                {
                    Actor!.SetAnimationRate(0);
                    _stoneStage = StoneStage.SecondJumpAir;
                }
                break;
            case StoneStage.SecondJumpAir:
                if (AdvanceImpaJump())
                {
                    _counter = timing.SecondLandingWait;
                    _stoneStage = StoneStage.SecondLandingWait;
                }
                break;
            case StoneStage.SecondLandingWait:
                if (CountDown())
                {
                    _counter = timing.SignTextPostFrames;
                    _context.ShowDialogue(_stoneRecord.Texts.Sign.Message, sourceTextId: _stoneRecord.Texts.Sign.Id);
                    _stoneStage = StoneStage.SignText;
                }
                break;
            case StoneStage.SignText:
                if (_context.DialogueOpen) break;
                _stoneStage = StoneStage.SignTextPost;
                goto case StoneStage.SignTextPost;
            case StoneStage.SignTextPost:
                if (CountDown())
                {
                    // native substate $09 publishes after Link's dispatch;
                    // linkCutscene2 observes02 on the following update.
                    _stoneSignal = 0x02;
                    _stonePrePushRunner.Start(_database.StonePrePushCommands);
                    Actor!.SetAnimationRate(1);
                    _stoneStage = StoneStage.LinkSelect;
                }
                break;
            case StoneStage.PrePushScript:
                break;
            case StoneStage.WaitingForPush:
                UpdateWaitingImpaAsNpc();
                PreventLinkFromLeavingStoneRoom(downPressed, rightPressed);
                UpdateStonePushAttempt(pushing);
                break;
            case StoneStage.PushStarted:
                // on this update the stone reaches substate 1, Link initializes
                // linkCutscene6, and the earlier retained Impa slot observes
                // cfd0=$06 before loading her response script.
                _stonePostPushRunner.Start(_database.StonePostPushCommands);
                _stoneStage = StoneStage.PostPushScript;
                AdvanceStoneMovement();
                break;
            case StoneStage.PostPushScript:
                break;
        }
    }

    private bool StoneNeedsUpdates =>
        _stoneStage is not (StoneStage.None or StoneStage.Inert or StoneStage.Moved);

    private bool StoneBlocksGameplay =>
        _stoneStage is not (
            StoneStage.None or StoneStage.Inert or StoneStage.Moved or
            StoneStage.WaitingForApproach or StoneStage.WaitingForPush);

    private void BeginStoneReaction()
    {
        ImpaStoneActorRecord stone = _stoneRecord.Actor;
        ImpaStoneTimingRecord timing = _stoneRecord.Timing;
        // impaSubid0 substate 1 clears wFollowingLinkObject and enabled bit 7
        // when the stone reaction begins. The high-level event remains in its
        // retained Following stage so the same Impa actor can resume later.
        _nativeActorEnabled &= 0x7f;
        ClearFollowingSlot();
        _context.Player.BeginCutsceneControl(owner: this);
        // setLinkIDOverride publishes the new ID for the following special-object pass.
        _context.Player.RequestExternalNativeLinkId(this, SpecialObjectId.LinkCutscene, 2);
        _stoneLinkInitializationPending = true;
        // substate $01 updates Impa's priority before detecting Link at
        // Y<$58/X<$78. Substates $02-$0a never update it again, so retain that
        // trigger-frame priority while she moves to the stone and Link walks
        // toward her.
        Actor!.SetFixedDrawPriority(Actor.ZIndex, withTerrainEffects: true);
        Actor.SetAnimationRate(1);
        Actor!.SetBlocksLink(false);
        Actor.SetFacingDirection(RoomEventResources.DirectionToward(
            Actor.Position, new Vector2(stone.TargetX, stone.TargetY)), restartAnimation: true);
        _jumpZFixed = 0;
        _jumpSpeedZ = timing.SpotJumpSpeedZ;
        _counter = timing.SpotHoldFrames;
        _stoneStage = StoneStage.SpotJumpHold;
        _context.Sound.PlaySound(_stoneRecord.Sounds.Spot);
    }

    private bool AdvanceImpaJump()
    {
        bool landed = OracleObjectMath.UpdateSpeedZ(
            ref _jumpZFixed,
            ref _jumpSpeedZ,
            _stoneRecord.Timing.Gravity);
        Actor!.SetScriptDrawOffset(landed
            ? Vector2.Zero
            : new Vector2(0, _jumpZFixed / 256.0f));
        return landed;
    }

    private void AdvanceImpaTowardStone()
    {
        ImpaStoneActorRecord stone = _stoneRecord.Actor;
        Vector2 target = new(stone.TargetX, stone.TargetY);
        int angle = OracleObjectMovement.Shared.RelativeAngle(
            _precisePosition, target);
        Actor!.Position = NativeObjectMovement.ApplySpeed(_context.Entities.RuntimeState,
            ref _precisePosition, _stoneRecord.Timing.ApproachSpeed, angle);

        if (Mathf.Abs(Actor.Position.X - target.X) > stone.CloseRadius ||
            Mathf.Abs(Actor.Position.Y - target.Y) > stone.CloseRadius)
        {
            return;
        }

        // impaSubid0 substate5 overwrites yh/xh only at arrival.
        SetImpaCoordinateHigh(target);
        Actor.SetAnimationRate(1.0f);
        Actor.SetFacingDirection(Vector2I.Up, restartAnimation: true);
        _counter = _stoneRecord.Timing.StoneWaitFrames;
        _stoneStage = StoneStage.AtStoneWait;
    }

    private void AdvanceStoneLinkPositioning()
    {
        // linkCutscene2 runs before ITEM/ENEMY/PART/INTERACTION and does not
        // inherit interactionRunScript's ordinary text freeze.
        ImpaStoneTimingRecord timing = _stoneRecord.Timing;
        if (_stoneLinkInitializationPending)
        {
            _stoneLinkInitializationPending = false;
            _context.Player.InitializeNativeCutsceneAppearance();
            ImpaStoneActorRecord stone = _stoneRecord.Actor;
            int angle = OracleObjectMovement.Shared.RelativeAngle(_context.Player.PrecisePosition,
                new Vector2(stone.TargetX, stone.TargetY));
            // linkCutscene2 state0 writes angle and selects the rounded animation mode;
            // convertAngleDeToDirection returns A but does not write Link.direction.
            _context.Player.SetNativeCutsceneAngle(angle, updateFacing: false);
            _context.Player.SetNativeCutsceneAnimation(((angle + 4) & 31) >> 3);
            return;
        }
        switch (_stoneStage)
        {
            case StoneStage.LinkSelect:
                _linkMovesXFirst = _context.Player.Position.Y > _stoneRecord.Actor.LinkTargetY;
                SelectStoneLinkAngle(firstAxis: true);
                _stoneStage = StoneStage.LinkFirstAxis;
                break;
            case StoneStage.LinkFirstAxis:
                if (AdvanceLinkTowardStoneAxis(_linkMovesXFirst))
                { _counter = timing.LinkAxisWaitFrames; _stoneStage = StoneStage.LinkAxisWait; }
                break;
            case StoneStage.LinkAxisWait:
                if (CountDown())
                { SelectStoneLinkAngle(firstAxis: false); _stoneStage = StoneStage.LinkSecondAxis; }
                break;
            case StoneStage.LinkSecondAxis:
                if (AdvanceLinkTowardStoneAxis(!_linkMovesXFirst))
                { _context.Player.SetNativeCutsceneAnimation(0); _counter = timing.LinkTargetWaitFrames; _stoneStage = StoneStage.LinkTargetWait; }
                break;
            case StoneStage.LinkTargetWait:
                if (CountDown())
                {
                    // Substate7 writes counter1=$10 AND publishes03 on this
                    // update; substate8 retains that counter without waiting.
                    _counter = timing.LinkFaceWaitFrames;
                    _context.Player.SetNativeCutsceneAngle(ObjectAngle.Up, updateFacing: false);
                    _context.Player.SetNativeCutsceneAnimation(0);
                    _stoneSignal = 0x03;
                    _stoneStage = StoneStage.PrePushScript;
                }
                break;
        }
    }

    private bool AdvanceLinkTowardStoneAxis(bool horizontal)
    {
        ImpaStoneActorRecord stone = _stoneRecord.Actor;
        Vector2 position = _context.Player.Position;
        float target = horizontal ? stone.LinkTargetX : stone.LinkTargetY;
        float coordinate = horizontal ? position.X : position.Y;
        // specialObjectAnimate precedes even the arrival-coordinate comparison.
        _context.Player.AnimateNativeCutsceneAnimation();
        if (Mathf.IsEqualApprox(coordinate, target))
            return true;

        _context.Player.AdvanceNativeCutsceneMovement(
            _context.Player.NativePlanarSpeed, _context.Player.NativePlanarAngle);
        return false;
    }

    private void SelectStoneLinkAngle(bool firstAxis)
    {
        ImpaStoneActorRecord stone = _stoneRecord.Actor;
        Vector2 position = _context.Player.Position;
        int angle = firstAxis
            ? _linkMovesXFirst
                ? position.X == stone.LinkTargetX ? ObjectAngle.Up : position.X < stone.LinkTargetX ? ObjectAngle.Right : ObjectAngle.Left
                : position.Y == stone.LinkTargetY ? ObjectAngle.Left : ObjectAngle.Down
            : _linkMovesXFirst ? ObjectAngle.Up : ObjectAngle.Left;
        _context.Player.SetNativeCutsceneAngle(angle, updateFacing: false);
        _context.Player.SetNativeCutsceneAnimation((angle & 31) >> 3);
    }

    private void BeginWaitingForStonePush()
    {
        _context.Player.EndCutsceneControl(this);
        // impaInCutscene.s substate $0a uses setLinkIDOverride(0).
        _context.Player.RequestExternalNativeLinkId(this, SpecialObjectId.Link);
        _context.Player.RequestNativeLinkInitialization(retainsPlanarMotion:true);
        _context.Player.Face(Vector2I.Up);
        // the completed move-away script is already on animation $01. Setting
        // impaScript_waitForRockToBeMoved does not reset that animation, and
        // its rungenericnpc command is not executed until substate $0b's next
        // interaction update.
        Actor!.SetDialogue(0, string.Empty, canFace: false);
        Actor.ClearFixedDrawPriority();
        Actor.SetBlocksLink(false);
        Actor.SetCollisionRadii(0, 0);
        _waitingNpc.BindObject(Actor);
        StonePlacement?.ResetPushCounter();
        _stoneStage = StoneStage.WaitingForPush;
    }

    private void UpdateWaitingImpaAsNpc()
    {
        // native substate $0b resolves collision before its script runs.
        var actor = Actor!;
        var radii = actor.ObjectCollisionBounds.Size / 2;
        PreventLinkFromPassing(actor, radii.Y, radii.X);
        _waitingNpc.AdvanceObjectUpdate(_context.Player);
        actor.SetBlocksLink(actor.ScriptButtonSensitive);
    }

    private void PreventLinkFromLeavingStoneRoom(bool downPressed, bool rightPressed)
    {
        ImpaStoneActorRecord stone = _stoneRecord.Actor;
        Vector2 position = _context.Player.Position;
        if (position.Y >= stone.LeaveY && downPressed)
        {
            _context.Player.SetScriptedPosition(new Vector2(position.X, stone.LeaveY));
            _context.ShowDialogue(_stoneRecord.Texts.Leave.Message);
        }
        else if (position.X >= stone.LeaveX && rightPressed)
        {
            _context.Player.SetScriptedPosition(new Vector2(stone.LeaveX, position.Y));
            _context.ShowDialogue(_stoneRecord.Texts.Leave.Message);
        }
    }

    private void UpdateStonePushAttempt(bool pushing)
    {
        bool centeredPush = CanPushStone(pushing);
        _context.Player.SetNativePushAnimationOverride(centeredPush ? 1 : 0);
        if (!centeredPush)
        {
            StonePlacement?.ResetPushCounter();
            return;
        }

        if (StonePlacement?.CountPush() != true)
            return;
        BeginStonePush();
    }

    private bool CanPushStone(bool pushing)
    {
        if (!pushing || StoneActor is null ||
            Input.IsActionPressed("attack") || Input.IsActionPressed("item"))
            return false;
        Vector2I facing = _context.Player.FacingVector;
        if (facing != Vector2I.Left && facing != Vector2I.Right)
            return false;
        Vector2 delta = StoneActor.Position - _context.Player.Position;
        bool centered = Mathf.Abs(delta.Y) <= 4.0f || Mathf.Abs(delta.X) <= 4.0f;
        return Mathf.Abs(delta.X) < 0x11 &&
            _context.Player.Position.Y < 0x2a && centered;
    }

    private void BeginStonePush()
    {
        // objectCheckLinkWithinDistance derives the stone angle from which
        // side Link occupies, rather than trusting his facing direction.
        _pushedRight = _context.Player.Position.X < StoneActor!.Position.X;
        StonePlacement!.BeginPush(_pushedRight ? ObjectAngle.Right : ObjectAngle.Left,
            _stoneRecord.Timing.StoneSpeed, _stoneRecord.Timing.StoneMoveFrames);
        Actor!.SetDialogue(0, string.Empty, canFace: false);
        // substate $0b updates relative priority before observing cfd0=$06;
        // substate $0c retains that value throughout the response script.
        Actor.SetFixedDrawPriority(Actor.ZIndex, withTerrainEffects: true);
        Actor.SetBlocksLink(false);
        _waitingNpc.Cancel();
        _context.Player.BeginCutsceneControl(owner: this);
        _context.Player.RequestExternalNativeLinkId(this, SpecialObjectId.LinkCutscene, 6);
        _context.Player.SetNativeCutsceneAngle(_pushedRight ? ObjectAngle.Right : ObjectAngle.Left, updateFacing: false);
        _context.Player.SetNativeCutsceneSpeed(_stoneRecord.Timing.LinkPushSpeed);
        _context.Player.SetNativePushAnimationOverride(1);
        _stoneLinkSubstate = -1;
        _stoneStage = StoneStage.PushStarted;
        // the later stone slot publishes this on the trigger update. Impa's
        // earlier slot observes it on the next pass before starting her script.
        _stoneSignal = 0x06;
        _context.Sound.PlaySound(_stoneRecord.Sounds.Push);
    }

    private void AdvanceStoneLink()
    {
        // linkCutscene6 is ID$08: its own animation bypasses ordinary WALK
        // selection and does not republish wForceLinkPushAnimation.
        int mode = _pushedRight ? 0x16 : 0x15;
        if (_stoneLinkSubstate < 0)
        {
            _stoneLinkSubstate = 0;
            _context.Player.InitializeNativeCutsceneAppearance();
            _context.Player.SetNativeCutsceneAnimation(mode);
        }
        if (_stoneLinkSubstate == 0)
        {
            // state0 falls through to state1/substate0 in the same visit.
            _context.Player.AnimateNativeCutsceneAnimation();
            _context.Player.PublishNativeCutsceneSprite(AgesLinkCutsceneDatabase.Shared.Frames(mode));
            if ((_context.Rooms.SaveData.GetRoomFlags(_stoneRecord.Actor.Group, _stoneRecord.Actor.Room) & 0xc0) != 0)
                _stoneLinkSubstate = 1;
            else
                _context.Player.AdvanceNativeCutsceneMovement(
                    _stoneRecord.Timing.LinkPushSpeed, _pushedRight ? ObjectAngle.Right : ObjectAngle.Left);
        }
        else if (_stoneLinkSubstate == 1 && _stoneSignal == 0x07)
        {
            _stoneLinkSubstate = 2;
            _context.Player.SetCutsceneSpriteFrame(null);
            _context.Player.SetNativeCutsceneAnimation(2);
        }
    }

    private void AdvanceStoneMovement()
    {
        if (StoneMoveCounter <= 0)
            return;
        // Link has already moved in his special-object phase. The stone's
        // later interaction clamps high bytes before decrementing/moving.
        PreventLinkFromPassing(
            StoneActor!,
            _stoneRecord.Actor.CollisionRadiusY,
            _stoneRecord.Actor.CollisionRadiusX);

        if (StonePlacement!.AdvancePush(_context.Entities.RuntimeState))
            FinishStoneMovement();
    }

    private void FinishStoneMovement()
    {
        ImpaStoneActorRecord stone = _stoneRecord.Actor;
        int x = _pushedRight ? stone.RightX : stone.LeftX;
        byte flag = (byte)(_pushedRight ? stone.RightRoomFlag : stone.LeftRoomFlag);
        StonePlacement!.FinishPush(x);
        _context.Rooms.SaveData.SetRoomFlag(stone.Group, stone.Room, flag);
        ApplyMovedStoneTile(x);
        StonePlacement!.Npc.SetBlocksLink(false);
        _context.Sound.PlaySound(_stoneRecord.Sounds.Stop);
        _context.Sound.PlaySound(_stoneRecord.Sounds.Solve);
    }

    private bool PreventLinkFromPassing(
        NpcCharacter blocker,
        float collisionRadiusY,
        float collisionRadiusX)
        => blocker.PreventPlayerPassing(
            _context.Player, collisionRadiusY, collisionRadiusX);

    private void RestoreStoneTiles()
    {
        ImpaStoneActorRecord stone = _stoneRecord.Actor;
        foreach (int x in new[] { stone.LeftX, stone.InitialX, stone.RightX })
        {
            Vector2 point = new(x, stone.MovedY);
            _context.Rooms.CurrentRoom.SetPositionTileAndCollision(
                point,
                _context.Rooms.CurrentRoom.GetOriginalMetatile(point),
                null,
                _context.AnimationTick());
        }
        _context.RoomView.QueueRedraw();
    }

    private void ApplyMovedStoneTile(int x)
    {
        ImpaStoneActorRecord stone = _stoneRecord.Actor;
        // triforceStone.s @setSolidTile and partCode5a write wRoomLayout and
        // wRoomCollisions directly; neither updates the background graphics.
        _context.Rooms.CurrentRoom.SetPositionTileAndCollision(
            new Vector2(x, stone.MovedY),
            (byte)stone.FinalLayoutTile,
            (byte)stone.FinalCollision,
            _context.AnimationTick(),
            preserveRenderedTile: true);
        _context.RoomView.QueueRedraw();
    }

    private void AdvanceHelpInteraction(bool upPressed)
    {
        switch (_helpStage)
        {
            case HelpStage.WaitingAtEdge:
                // interaction6b_checkLinkPressedUpAtScreenEdge first checks
                // wScrollMode==$01. Incoming state zero can see the source
                // edge coordinate while the native scroll still owns Link.
                if (_context.Entities.RuntimeState.ReadField("wScrollMode") != 1 ||
                    !upPressed || _context.Player.Position.Y >= _helpRecord.EdgeY)
                    return;
                _helpStage = HelpStage.Script;
                _helpInteraction!.WriteByte(0x45, 1);
                _helpRunner.Start(_database.HelpCommands);
                AdvanceHelpScript();
                break;
            case HelpStage.Script:
                AdvanceHelpScript();
                break;
        }
    }

    // The controller has already been deleted: these are ordinary Link visits,
    // not interaction visits. The first is on the following gameplay update.
    private void AdvanceHelpSimulatedInput()
    {
        _counter--;
        _context.Player.AdvanceNormalGroundSimulatedInput(Vector2I.Up);
        // The shared screen-boundary check runs after all object phases.
        // Starting the transition here would reset Link's published normal
        // motion and advance destination object graphics on the same visit.
        if (_counter == 0)
        {
            _helpStage = HelpStage.None;
            _context.Player.EndCutsceneControl(this);
        }
    }

    private void AdvanceHelpScript()
    {
        _helpRunner.AdvanceFrame();
        if (_helpInteraction is not { } interaction) return;
        if (_helpStage == HelpStage.SimulatedInput)
        {
            // miscellaneous1.s: the controller deletes on installing simulated input,
            // not after the input completes or after the next room is initialized.
            _context.Entities.RetireEntity(interaction);
            _helpInteraction = null;
        }
        else interaction.WriteByte(0x46, _helpRunner.Counter);
    }

    private void UpdateFakeOctoroks()
    {
        foreach (FakeOctorokState state in _fakeOctoroks)
        {
            switch (state.Stage)
            {
                case FakeOctorokStage.WaitingForSignal:
                    if (_encounterSignal == 0x01)
                    {
                        state.Counter = state.Record.SignalWaitFrames;
                        state.Stage = FakeOctorokStage.SignalWait;
                    }
                    break;
                case FakeOctorokStage.SignalWait:
                    state.Counter--;
                    if (state.Counter == 0)
                    {
                        state.Actor.SetScriptAnimation(state.Record.FleeAnimation);
                        // impaOctorokCode calls interactionAnimate once, then
                        // interactionAnimate2Times in substates 2 and 3.
                        state.Actor.SetAnimationRate(3.0f);
                        state.Counter = state.Record.FleeCounter;
                        state.Stage = FakeOctorokStage.FleeDelay;
                    }
                    break;
                case FakeOctorokStage.FleeDelay:
                    state.Counter--;
                    if (state.Counter == 0)
                    {
                        // impaOctorokCode plays this before entering the
                        // boundary-checked movement substate.
                        _context.Sound.PlaySound(SoundId.SndThrow);
                        state.Stage = FakeOctorokStage.Moving;
                    }
                    break;
                case FakeOctorokStage.Moving:
                    if (!OracleObjectMath.IsInsideOriginalScreenBoundary(
                        OracleObjectMath.NormalizeSourceScreenPosition(
                            _context.Transitions.WorldToGameplayScreen(state.Actor.Position))))
                    {
                        state.Actor.SetActive(false);
                        state.Stage = FakeOctorokStage.Finished;
                        break;
                    }
                    EnsureObjectSpeed(state.Record.Speed, 0x78, "fake Octorok escape");
                    state.Position = NativeObjectMovement.ApplySpeed(_context.Entities.RuntimeState,
                        state.Position, state.Record.Speed, state.Record.Angle);
                    state.Actor.Position = state.Position.PixelPosition;
                    break;
            }
        }
    }

    public override RoomEventContext Context => _context;
    public override void SetInputEnabled(bool enabled) =>
        throw UnsupportedCommand($"set input enabled={enabled}");
    public override void SetGlobalFlag(int flag) =>
        throw UnsupportedCommand($"set global flag ${flag:x2}");
    bool ICutsceneCommandHost.HasActorBinding(CutsceneActorId actor) =>
        actor.Value == "Impa";

    void ICutsceneCommandHost.SetMenuEnabled(bool enabled)
    {
        if (!_helpRunner.Active || enabled)
        {
            throw new InvalidOperationException(
                $"The active Impa command stream cannot set menu enabled={enabled}.");
        }
        // the help phase owns wMenuDisabled until its simulated-input handoff;
        // it does not replace Link's special-object ID or cancel his items.
        _helpInput.SetMenuDisabled(1);
    }

    void ICutsceneCommandHost.SetDisabledObjects(int value)
    {
        if (!_helpRunner.Active || value is not (0x00 or 0x01))
        {
            throw new InvalidOperationException(
                $"The active Impa command stream cannot set wDisabledObjects=${value:x2}.");
        }
        // miscellaneous1.s: the help script writes the actual object mask.
        _helpInput.SetDisabledObjects((byte)value);
    }

    bool ICutsceneCommandHost.MemoryEquals(string binding, int value)
    {
        if (_stonePostPushRunner.Active && binding == "w1Link.angle")
            return (_pushedRight ? 0x08 : 0x18) == value;
        if (binding == "wTmpcfc0.genericCutscene.cfd0")
        {
            return _stonePrePushRunner.Active
                ? _stoneSignal == value
                : _encounterSignal == value;
        }
        throw new InvalidOperationException(
            $"The active Impa command stream cannot read unknown binding '{binding}'.");
    }

    void ICutsceneCommandHost.ShowText(int textId, string message)
    {
        if (_helpRunner.Active)
        {
            if (textId != _helpRecord.TextId || message != _helpRecord.Text)
            {
                throw new InvalidOperationException(
                    $"interaction6b_subid00 requested unknown or divergent TX_{textId:x4}.");
            }
            _context.ShowDialogue(message, _helpRecord.TextboxPosition, sourceTextId: textId);
            return;
        }

        if (_stonePrePushRunner.Active)
        {
            ImpaStoneText stoneText = textId switch
            {
                var id when id == _stoneRecord.Texts.Request.Id =>
                    _stoneRecord.Texts.Request,
                var id when id == _stoneRecord.Texts.Hesitation.Id =>
                    _stoneRecord.Texts.Hesitation,
                var id when id == _stoneRecord.Texts.Failure.Id =>
                    _stoneRecord.Texts.Failure,
                _ => throw new InvalidOperationException(
                    $"impaScript_moveAwayFromRock requested unknown TX_{textId:x4}.")
            };
            if (message != stoneText.Message)
            {
                throw new InvalidOperationException(
                    $"impaScript_moveAwayFromRock TX_{textId:x4} diverges from imported text.");
            }
            _context.ShowDialogue(message, sourceTextId: textId);
            return;
        }

        if (_stonePostPushRunner.Active)
        {
            ImpaStoneText thanks = _stoneRecord.Texts.Thanks;
            if (textId != thanks.Id || message != thanks.Message)
            {
                throw new InvalidOperationException(
                    $"impaScript_rockJustMoved requested unknown or divergent TX_{textId:x4}.");
            }
            _context.ShowDialogue(message, sourceTextId: textId);
            return;
        }

        string expected = textId switch
        {
            var id when id == _record.TextId => _record.Text,
            var id when id == _record.LinkedTextId => _record.LinkedText,
            _ => throw new InvalidOperationException(
                $"impaScript0 requested unknown TX_{textId:x4}.")
        };
        if (message != expected)
        {
            throw new InvalidOperationException(
                $"impaScript0 TX_{textId:x4} diverges from imported text.");
        }
        _context.ShowDialogue(message, sourceTextId: textId);
    }

    void ICutsceneCommandHost.SetActorAnimation(
        string actor,
        int animation,
        string encodedAnimation) =>
        RequireImpaCommandActor(actor).SetScriptAnimation(encodedAnimation);

    void ICutsceneCommandHost.SetActorMovementAnimation(
        string actor,
        int angle,
        string encodedAnimation)
    {
        NpcCharacter impa = RequireImpaCommandActor(actor);
        Vector2 direction = OracleObjectMath.StrictCardinalVector(angle);
        impa.SetFacingDirection(new Vector2I(
            Mathf.RoundToInt(direction.X), Mathf.RoundToInt(direction.Y)), restartAnimation: true);
        SetImpaCoordinateHigh(impa.Position);
    }

    void ICutsceneCommandHost.SetActorCollisionRadii(
        string actor,
        int radiusY,
        int radiusX) =>
        RequireImpaCommandActor(actor).SetCollisionRadii(radiusY, radiusX);

    void ICutsceneCommandHost.MoveActorAtSpeed(string actor, int speed, int angle)
    {
        if (_stonePostPushRunner.Active)
        {
            ImpaStoneTimingRecord timing = _stoneRecord.Timing;
            if (speed != timing.LeftCorrectionSpeed &&
                speed != timing.ResponseRightSpeed && speed != timing.FinalSpeed)
            {
                throw new InvalidOperationException(
                    $"Impa's room 0:59 post-push script used unexpected speed ${speed:x2}.");
            }
        }
        else
        {
            int expectedSpeed = _stonePrePushRunner.Active
                ? _stoneRecord.Timing.BackAwaySpeed
                : _record.ImpaSpeed;
            string context = _stonePrePushRunner.Active
                ? "Impa's room 0:59 pre-push retreat"
                : "Impa's room 0:6a movement";
            EnsureObjectSpeed(speed, expectedSpeed, context);
        }
        RequireImpaCommandActor(actor).Position =
            NativeObjectMovement.ApplySpeed(_context.Entities.RuntimeState,
                ref _precisePosition, speed, angle);
    }

    void ICutsceneCommandHost.SetActorVisible(string actor, bool visible) =>
        RequireImpaCommandActor(actor).SetScriptVisible(visible);

    void ICutsceneCommandHost.WriteMemory(string binding, int value)
    {
        if (_stonePrePushRunner.Active &&
            binding == "wTmpcfc0.genericCutscene.cfd0" && value == 0x04)
        {
            _stoneSignal = value;
            return;
        }
        if (_stonePostPushRunner.Active &&
            binding == "wTmpcfc0.genericCutscene.cfd0" && value == 0x07)
        {
            _stoneSignal = value;
            return;
        }
        throw new InvalidOperationException(
            $"The active Impa command stream cannot write '{binding}'=${value:x2}.");
    }

    void ICutsceneCommandHost.OrRoomFlag(int flag)
    {
        if (_helpRunner.Active)
        {
            if (flag != _helpRecord.RoomFlag)
            {
                throw new InvalidOperationException(
                    $"interaction6b_subid00 requested room flag ${flag:x2}, " +
                    $"expected ${_helpRecord.RoomFlag:x2}.");
            }
            _context.Rooms.SaveData.SetRoomFlag(
                _helpRecord.Group, _helpRecord.Room, (byte)flag);
            return;
        }

        if (flag != _record.RoomFlag)
        {
            throw new InvalidOperationException(
                $"impaScript0 requested room flag ${flag:x2}, expected ${_record.RoomFlag:x2}.");
        }
        _context.Rooms.SaveData.SetRoomFlag(
            _record.Group, _record.Room, (byte)flag);
    }

    void ICutsceneCommandHost.RunNativeHandler(string handler)
    {
        if (_helpRunner.Active && handler == "installHelpSimulatedInput")
        {
            _context.Player.BeginSimulatedInputControl(this);
            _counter = _helpRecord.InputUpFrames;
            _helpStage = HelpStage.SimulatedInput;
            return;
        }
        throw new InvalidOperationException(
            $"The active Impa command stream requested unknown native handler '{handler}'.");
    }

    void ICutsceneCommandHost.ScriptEnded()
    {
        if (_helpRunner.Active)
        {
            if (_helpStage != HelpStage.SimulatedInput ||
                !_context.Rooms.SaveData.HasRoomFlag(
                    _helpRecord.Group, _helpRecord.Room, (byte)_helpRecord.RoomFlag))
            {
                throw new InvalidOperationException(
                    "interaction6b_subid00 ended before installing simulated input " +
                    "and setting room flag $40.");
            }
            return;
        }

        if (_stonePrePushRunner.Active)
        {
            if (_stoneSignal != 0x04)
            {
                throw new InvalidOperationException(
                    "impaScript_moveAwayFromRock ended before writing cfd0=$04.");
            }
            BeginWaitingForStonePush();
            return;
        }

        if (_stonePostPushRunner.Active)
        {
            if (_stoneSignal != 0x07)
            {
                throw new InvalidOperationException(
                    "impaScript_rockJustMoved ended before writing cfd0=$07.");
            }
            _context.Player.SetNativePushAnimationOverride(0);
            _context.Player.SetCutsceneSpriteFrame(null);
            _context.Player.EndCutsceneControl(this);
            // setLinkIDOverride(0) initializes ordinary Link on his next pass.
            _context.Player.RequestExternalNativeLinkId(this, SpecialObjectId.Link);
            _context.Player.RequestNativeLinkInitialization(retainsPlanarMotion:true);
            _context.Player.Face(Vector2I.Down);
            Actor!.SetDialogue(0, string.Empty, canFace: false);
            BeginFollowing();
            _stoneStage = StoneStage.Moved;
            return;
        }

        if (!_context.Rooms.SaveData.HasRoomFlag(
            _record.Group, _record.Room, (byte)_record.RoomFlag))
        {
            throw new InvalidOperationException(
                "impaScript0 ended before setting room flag $40.");
        }
        _context.Player.EndCutsceneControl(this);
        _context.Player.RequestExternalNativeLinkId(this, SpecialObjectId.Link);
        _context.Player.RequestNativeLinkInitialization(retainsPlanarMotion:true);
        _context.Player.Face(Vector2I.Up);
        BeginFollowing();
    }

    private NpcCharacter RequireImpaCommandActor(string actor)
    {
        if (actor != "Impa" || Actor is null)
            throw new InvalidOperationException(
                $"Unknown active Impa command-stream actor '{actor}'.");
        return Actor;
    }

    private void BeginFollowing()
    {
        Actor!.ClearFixedDrawPriority();
        Actor!.SetDirectionalAnimations(
            _record.UpAnimation,
            _record.RightAnimation,
            _record.DownAnimation,
            _record.LeftAnimation);
        // resetFollowingLinkPath copies yh/xh, preserving the follower's lows.
        _followerPresentationOffset = Vector2.Zero;
        SetImpaCoordinateHigh(_context.Player.Position);
        Actor.SetBlocksLink(false);
        Actor.SetFacingDirection(_context.Player.FacingVector);
        Actor.SetAnimationRate(0);
        _followerDirection = _context.Player.FacingVector;
        _followerAnimationDirection = Vector2I.Up; // var39 initializes to zero
        var position = OracleObjectPosition.FromPixels(_precisePosition);
        _followerAnimationPosition = new Vector2I(position.XFixed >> 8, position.YFixed >> 8);
        Actor.UpdateDrawPriority(_context.Player, withTerrainEffects: true);
        _linkPath.Reset(_context.Player.FacingVector, _context.Player.Position);
        _followRoom = _context.Rooms.CurrentRoom;
        _stage = ImpaIntroEventStage.Following;
        _followerSlot = _context.Entities.InteractionSlot(Actor);
        _context.Entities.RegisterNativeLinkFollower(_followerSlot);
        _nativeActorEnabled |= 0x82; // @beginFollowingLink sets both bits.
        _followingLinkObjectActive = true;
    }

    private void ClearFollowingSlot()
    {
        if (_followerSlot >= 0)
            _context.Entities.UnregisterNativeLinkFollower(_followerSlot);
        _followerSlot = -1;
        _followingLinkObjectActive = false;
    }

    internal void ReleaseFollower(NpcCharacter actor)
    {
        if (ReferenceEquals(Actor, actor)) ClearFollowingSlot();
    }

    internal void ConfigureScriptAnimationRate(NpcCharacter actor)
    {
        if (!ReferenceEquals(Actor, actor)) return;
        // impaAnimateAndRunScript runs the native speed-based animation
        // helper BEFORE the script decrements or installs counter2.
        CutsceneCommandRunner? runner = _encounterRunner.Active ? _encounterRunner :
            _stonePrePushRunner.Active ? _stonePrePushRunner :
            _stonePostPushRunner.Active ? _stonePostPushRunner : null;
        if (runner is null) return;
        var binding = new CutsceneActorId("Impa");
        actor.SetAnimationRate(NpcCharacter.NativeAnimationUpdatesBySpeed(
            runner.MovementCounter(binding), runner.ActorSpeed(binding)));
    }

    internal void UpdateFollowerAnimation(Player player)
    {
        EnsureImpaMusicOverride();
        // Impa's own handler runs before the global follower tail. Its
        // var37/var38 cache genuinely retains C when Y changes: the priority
        // helper leaves $c0, or setAnimation leaves its first OAM index.
        Actor!.UpdateDrawPriority(player.PrecisePosition + _followerPresentationOffset, withTerrainEffects: true);
        int c = 0xc0;
        if (_followerDirection != _followerAnimationDirection)
        {
            _followerAnimationDirection = _followerDirection;
            Actor.SetFacingDirection(_followerDirection, restartAnimation: true);
            c = _database.FollowerInitialOam[OracleObjectMath.StrictCardinalDirectionIndex(_followerDirection)];
        }

        var position = OracleObjectPosition.FromPixels(_precisePosition);
        int x = position.XFixed >> 8, y = position.YFixed >> 8;
        if (y != _followerAnimationPosition.Y || x != _followerAnimationPosition.X)
        {
            if (y == _followerAnimationPosition.Y) c = x;
            _followerAnimationPosition = new Vector2I(c, y);
            Actor.AdvanceAnimationUpdates(2);
        }
    }

    internal void AdvanceFollowerPath(Player player)
    {
        // bank1.checkUpdateFollowingLinkObject runs in the shared object
        // tail, after boundary clamping and the actual scroll advancement.
        if (!_followingLinkObjectActive ||
            !_linkPath.Advance(player.FacingVector, player.PrecisePosition, out var old)) return;
        SetImpaCoordinateHigh(old.Position);
        _followerDirection = old.Direction;
    }

    private void SetImpaCoordinateHigh(Vector2 position)
    {
        _precisePosition = OracleObjectMath.ToPixelPosition(position) +
            (_precisePosition - OracleObjectMath.ToPixelPosition(_precisePosition));
        Actor!.Position = OracleObjectMath.ToPixelPosition(_precisePosition) + _followerPresentationOffset;
    }

    private void EnsureImpaMusicOverride()
    {
        // impaSubid0 forces MUS_FAIRY_FOUNTAIN at volume 3 throughout
        // substates $00-$0d, except on the two screens where Nayru's music is
        // allowed to own the sequence.
        int room = _context.Rooms.CurrentRoom.Id;
        if (room is 0x39 or 0x49)
            return;
        _context.Sound.PlayMusicIfChanged(SoundId.MusFairyFountain);
        _context.Sound.SetMusicVolume(3);
    }

    private void OnScrollingTransitionFinished(Vector2I direction)
    {
        if (!Following || !_resetFollowerAfterScroll)
            return;
        if (direction != _followerScrollDirection)
        {
            throw new InvalidOperationException(
                $"Following Impa expected scroll direction {_followerScrollDirection}, got {direction}.");
        }

        _followerPresentationOffset = Vector2.Zero;
        SetImpaCoordinateHigh(_linkPath.ResetAfterScroll(direction, _context.Player.PrecisePosition));
        Actor!.UpdateDrawPriority(_context.Player, withTerrainEffects: true);
        _resetFollowerAfterScroll = false;
    }

    private void BeginWait(ImpaIntroEventStage stage, int frames)
    {
        _stage = stage;
        _counter = frames;
    }

    private bool CountDown()
    {
        if (_counter > 0)
            _counter--;
        return _counter == 0;
    }

    // impaAnimateAndDecCounter1 returns NZ after decrementing any positive value,
    // including 1 -> 0. Only an entry with counter1 already zero advances its caller.
    private bool ImpaWaitCounterElapsed()
    {
        if (_counter == 0) return true;
        --_counter;
        if (_counter == 0) Actor!.SetAnimationRate(0);
        return false;
    }

    private static void EnsureObjectSpeed(int actual, int expected, string context)
    {
        if (actual != expected)
        {
            throw new InvalidOperationException(
                $"Unsupported {context} speed ${actual:x2}; expected ${expected:x2}.");
        }
    }
}

internal enum StoneStage
{
    None,
    Inert,
    Moved,
    WaitingForApproach,
    SpotJumpHold,
    SpotJumpAir,
    FirstLandingWait,
    FirstText,
    FirstTextPost,
    ApproachStone,
    AtStoneWait,
    SecondJumpHold,
    SecondJumpAir,
    SecondLandingWait,
    SignText,
    SignTextPost,
    LinkSelect,
    LinkFirstAxis,
    LinkAxisWait,
    LinkSecondAxis,
    LinkTargetWait,
    LinkFaceWait,
    PrePushScript,
    WaitingForPush,
    PushStarted,
    PostPushScript
}


internal enum ImpaIntroEventStage
{
    None,
    InteractionInitialize,
    LinkInitialize,
    LinkInitialWait,
    LinkHorizontal,
    LinkCenterWait,
    LinkApproach,
    WaitingForScript,
    Following
}

internal enum HelpStage
{
    None,
    WaitingAtEdge,
    Script,
    SimulatedInput
}

internal enum FakeOctorokStage
{
    WaitingForSignal,
    SignalWait,
    FleeDelay,
    Moving,
    Finished
}


namespace Oracles;

internal sealed class NayruIntroEvent :
    RoomCutsceneCommandHost,
    IRoomEvent,
    IUpdatesDuringDialogueRoomEvent,
    ICutsceneCommandHost
{

    private readonly RoomEventContext _context;
    private readonly RoomSession _rooms;
    private readonly RoomEntityManager _entities;
    private readonly AgesRoomTransitionController _transitions;
    private readonly Player _player;
    private readonly RoomView _roomView;
    private readonly InventoryState _inventory;
    private readonly TreasureDatabase _treasures;
    private readonly Func<long> _animationTick;
    private readonly ImpaIntroEvent _impaEvent;
    private readonly NayruIntroEventDatabase _nayruDatabase;
    private readonly NayruIntroEventRecord _nayruRecord;
    private readonly CanvasLayer _nayruInterfaceLayer;
    private readonly ColorRect _nayruFade;
    private readonly FixedUpdateFadeController _nayruRoomReturnFade;
    private bool _nayruReturningRoom;
    private readonly Hud _nayruHud;
    private readonly NayruActorRegistry _nayruActors;
    private readonly List<FleeingAudience> _nayruFleeingAudience = new();
    private readonly Dictionary<string, (CutsceneCommandRunner Runner, ScriptActorBinding<NpcCharacter> Binding)> _audienceScripts = new(StringComparer.Ordinal);
    private int _monkeyTalkDirection;
    private static readonly string[] AudienceContactOrder = ["Bear", "Monkey", "Rabbit", "Boy"];
    private readonly List<TimedNayruEffect> _nayruEffects = new();
    private readonly List<LightningRoomEntity> _nayruLightning = new();
    private enum PortalControllerState { Inactive, WaitForRalph, WaitForLightning, Open, BeforeCaption, CaptionHold, VignetteFadeOut, VignetteFadeIn, VignetteReady, AftermathFadeIn, AftermathReady }
    private PortalControllerState _portalController;
    private readonly List<(FloatingMusicNoteRoomEntity Note, Vector2 Origin, bool Left)> _singingNotes = new();
    private readonly List<NayruVignetteMonkeyState> _nayruVignetteMonkeys = new();
    private readonly CutsceneCommandRunner _commandRunner;
    private readonly CutsceneCommandRunner _bearRunner;
    private bool _bearTalked;
    private readonly CutsceneCommandRunner _birdRunner;
    private bool _birdTalked;
    private bool _birdAlwaysUpdates;
    private bool _birdHopping;
    private int _birdTalkZ, _birdTalkSpeedZ, _birdTalkDirection;
    private readonly NayruGhostScriptHost _ghostScript;
    private readonly ActorOwnedCutsceneScript _humanVeranScript;
    private readonly ActorOwnedCutsceneScript _ghostChargeTail;
    private readonly ActorOwnedCutsceneScript _nayruPossessionScript;
    private readonly ActorOwnedCutsceneScript _ralphPossessionScript;
    private readonly ActorOwnedCutsceneScript _nayruTravelScript;
    private readonly ActorOwnedCutsceneScript _vignetteOldManScript, _vignetteGirlScript;
    private readonly LightningVillagerState _vignetteGuyState = new(), _vignetteGirlState = new();
    private sealed class LightningVillagerState
    {
        public int Substate, Counter1, AnchorX, ZFixed, SpeedZ;
        public void Clear() => Substate = Counter1 = AnchorX = ZFixed = SpeedZ = 0;
    }
    private readonly NayruPortalMotion _nayruPortalMotion;
    private bool _ghostChargeHidden, _ghostEmergencePending;
    private readonly CutsceneNativeBlockingCommand _ghostRiseCommand;
    private readonly int _ghostRiseSpeed, _ghostRevealUpdates;
    private readonly NayruLinkCutsceneMotion _linkMotion;
    private int _ghostRiseCounter = -1;
    private NayruStage _nayruStage;
    private bool _linkCutsceneInitializationPending;
    private bool _linkRoomRestorePending;
    private bool _roomRestoreFromSinging;
    private bool _nayruPossessionAnimationPending;
    private readonly HashSet<string> _ghostReactionActors = new(StringComparer.Ordinal);
    private int _linkGreetingCounter = -1;
    private bool _linkGreetingSignalPending;
    private bool _linkRevealSignalPending;
    private OracleRoomData? _nayruRoom;
    private NayruSingingScreen? _nayruSingingScreen;
    private int _nayruAudienceMask;
    private int _nayruSingingElapsed;
    private int _nayruSingingScrollCounter;
    private ChestTreasureEffect? _nayruSwordEffect;
    private int _nayruNoteSpawnCount;
    private int _nayruLightningSpawnCount;
    private int _nayruGhostRevealFlickerRemaining;
    private bool _nayruTrackLinkVeranFacing;
    private bool _nayruTrackRalphVeranFacing;
    private bool _nayruUpdateVeranFacingTarget;
    private Vector2 _nayruVeranFacingTarget;
    private bool _nayruNayruHeldVeranFacing;
    private NayruPossessionState? _nayruPossessionState;
    private bool _nayruGhostRumbling;
    private int _nayruGhostShakeBaseX;
    private int _impaRecoveryElapsed = -1;
    private bool _nayruTrackAftermathRalphFacing;
    private int _nayruVignetteIndex = -1;
    private int _nayruVignetteElapsed;
    private bool _vignetteLoadedThisUpdate;
    private int _nayruVignetteExclamationCount;
    private NayruStoneChildVignette? _stoneChildVignette;
    private int _aftermathPaletteElapsed = -1;
    private bool _impaCollapsePending;
    private int _counter;
    private int _nativeZFixed;
    private int _nativeSpeedZ;
    private float _nativeStartAlpha;
    private OracleObjectPosition _bearObjectPosition;
    private OracleObjectPosition _ghostRisePosition;

    private ImpaIntroEventDatabase _impaDatabase => _impaEvent.Database;
    private NpcCharacter? _impa
    {
        get => _impaEvent.Actor;
        set => _impaEvent.Actor = value;
    }

    public NayruIntroEvent(RoomEventContext context, ImpaIntroEvent impaEvent)
    {
        _context = context;
        _rooms = context.Rooms;
        _entities = context.Entities;
        _transitions = context.Transitions;
        _player = context.Player;
        _roomView = context.RoomView;
        _inventory = context.Inventory;
        _treasures = context.Treasures;
        _animationTick = context.AnimationTick;
        _impaEvent = impaEvent;
        _nayruInterfaceLayer = context.InterfaceLayer;
        _nayruFade = context.Fade;
        _nayruRoomReturnFade = new FixedUpdateFadeController(_nayruFade);
        _nayruHud = context.Hud;
        _nayruDatabase = new NayruIntroEventDatabase();
        _nayruRecord = _nayruDatabase.Event;
        _nayruPortalMotion = new(_nayruRecord);
        _nayruActors = new NayruActorRegistry(_rooms, _entities, _nayruDatabase);
        _commandRunner = new CutsceneCommandRunner(this);
        _bearRunner = new CutsceneCommandRunner(this);
        _birdRunner = new CutsceneCommandRunner(this);
        _ghostScript = new NayruGhostScriptHost(context, _nayruDatabase.GhostCommands);
        _humanVeranScript = new ActorOwnedCutsceneScript(this, "HumanVeran", _nayruDatabase.HumanVeranCommands);
        _ghostChargeTail = new ActorOwnedCutsceneScript(this, "GhostVeran", _nayruDatabase.GhostChargeTailCommands,
            HideGhostVeranAfterPossession);
        _nayruPossessionScript = new ActorOwnedCutsceneScript(this, "Nayru", _nayruDatabase.PossessionCommands,
            static _ => { }); // Native Nayru substate 2 advances without deleting her.
        _nayruTravelScript = new ActorOwnedCutsceneScript(this, "Nayru", _nayruDatabase.PortalTravelCommands);
        _vignetteOldManScript = new ActorOwnedCutsceneScript(this, "VignetteOldMan", _nayruDatabase.VignetteOldManCommands, static _ => { });
        _vignetteGirlScript = new ActorOwnedCutsceneScript(this, "VignetteGirl", _nayruDatabase.VignetteGirlCommands);
        _ralphPossessionScript = new ActorOwnedCutsceneScript(this, "Ralph", _nayruDatabase.RalphPossessionCommands,
            static _ => { }); // Native Ralph substate 1 retains the interaction.
        _ghostRiseCommand = _nayruDatabase.Commands.OfType<CutsceneNativeBlockingCommand>()
            .Single(command => command.Handler == "GhostInitialRise");
        var ghostOperands = _ghostRiseCommand.Payload.Split(',');
        if (ghostOperands.Length != 2)
            throw new InvalidOperationException("The imported ghost rise requires speed and reveal counter.");
        _ghostRiseSpeed = Convert.ToInt32(ghostOperands[0], 16);
        _ghostRevealUpdates = Convert.ToInt32(ghostOperands[1], 16);
        _linkMotion = new NayruLinkCutsceneMotion(context, this,
            _nayruDatabase.Commands.OfType<CutsceneNativeBlockingCommand>().Single(command => command.Handler == "VeranReaction"),
            _nayruDatabase.Commands.OfType<CutsceneNativeBlockingCommand>().Single(command => command.Handler == "LinkAftermathMotion"));
    }

    public bool HasState => _nayruStage != NayruStage.None;
    public bool BlocksGameplay =>
        _nayruStage == NayruStage.BearLead ? _player.IsCutsceneControlOwner(this) :
            _nayruStage is not (NayruStage.None or NayruStage.Crowd);
    public bool OwnsGameLogic => _nayruStage is NayruStage.SingingFadeIn or NayruStage.Singing or
        NayruStage.SingingFadeOut or NayruStage.Script or NayruStage.SingingRequested or
        NayruStage.SingingSetup or NayruStage.SingingRestoreRoom;
    internal bool IntroCompleted => _rooms.SaveData.HasGlobalFlag(_nayruRecord.IntroFlag);
    internal int Counter => _counter;
    internal NayruGhostScriptHost GhostScript => _ghostScript;
    internal CutsceneCommandRunner CommandRunner => _commandRunner;
    internal Vector2 GhostRisePosition => _ghostRisePosition.PrecisePosition;
    internal int GhostRevealUpdates => _ghostRevealUpdates;

    public void UpdateSpecialObjectFrame()
    {
        if (!_player.NativeObjectSlotAllocated) return;
        if (_linkCutsceneInitializationPending)
        {
            // bear @substate0 sets the ID override; linkCutscene3 state0
            // sets animation $01 on Link's following special-object visit.
            _linkCutsceneInitializationPending = false;
            _player.SetNativeCutsceneAnimation(1);
            return;
        }
        if (_linkRoomRestorePending)
        {
            // linkCutscene3 substate0 observes the native room-return signal
            // before the interaction pass, preserving the incoming direction.
            _linkRoomRestorePending = false;
            _player.SetNativeCutsceneCoordinates(0x30, 0x78);
            _player.SetNativeCutsceneAnimation(1);
            return;
        }
        if (_nayruStage != NayruStage.Script)
            return;
        // linkCutscene3 substates 1-3: Ralph writes $0a, Link installs
        // counter $1e on its own next visit and changes animation on zero.
        // Neither the wait nor specialObjectSetAnimation writes direction.
        if (_linkGreetingSignalPending)
        {
            _linkGreetingSignalPending = false;
            _linkGreetingCounter = 0x1e;
        }
        else if (_linkGreetingCounter > 0 && --_linkGreetingCounter == 0)
            _player.SetNativeCutsceneAnimation(0);
        if (_linkRevealSignalPending)
        {
            _linkRevealSignalPending = false;
            _player.SetNativeCutsceneAnimation(2);
        }
        if (_commandRunner.CurrentCommand is CutsceneNativeBlockingCommand command)
        {
            if (command.Handler == "VeranReaction" && !_linkMotion.ReactionStarted &&
                _entities.RuntimeState.ReadWramByte(0xcfd0) == 0x11)
            {
                _linkMotion.StartReaction();
                return; // native setup installs counter$16 without moving.
            }
            if (command.Handler == "LinkAftermathMotion" && !_linkMotion.AftermathStarted)
                _linkMotion.StartAftermath();
        }
        // Link's special-object slot reads the last completed ghost
        // interaction visit, before that interaction publishes this update.
        if (_nayruTrackLinkVeranFacing && _entities.RuntimeState.ReadWramByte(0xcfd2) != 0)
        {
            // linkCutscene3 substate8 selects animation03 without writing
            // the retained direction byte.
            _player.SetNativeCutsceneAnimation(3);
            _nayruTrackLinkVeranFacing = false;
        }
        else if (_nayruTrackLinkVeranFacing && (_entities.FrameCounter & 7) == 0)
        {
            Vector2I facing = RoomEventResources.DirectionToward(_player.Position, _nayruVeranFacingTarget);
            if (_player.FacingVector != facing) SetLinkCutsceneFacing(facing);
            Observe("LinkVeranFacing", "Player", DirectionMask(facing));
            if (!_nayruUpdateVeranFacingTarget)
                Observe("GhostTrackingPhase", "Player", 0x08);
        }
        Vector2 before = _player.PrecisePosition;
        _linkMotion.AdvanceFrame();
        if (_player.PrecisePosition != before)
        {
            Observe("ActorPosition", "Player", position: _player.Position);
            if (_player.Walking && _nayruActors.ContainsKey("AftermathRalph"))
                Observe("AftermathLinkWalk", "Player", position: _player.Position);
        }
    }

    internal bool Matches(int group, OracleRoomData room) =>
        group == _nayruRecord.Group && room.Id == _nayruRecord.Room;

    internal int CurrentStage => (int)_nayruStage;
    internal NayruActorRegistry ActorRegistry => _nayruActors;
    internal int CurrentVignetteIndex => _nayruVignetteIndex;
    internal int VignetteElapsed => _nayruVignetteElapsed;

    internal void RestoreCompletedPortal(int group, OracleRoomData room)
    {
        if (group != _nayruRecord.Group || room.Id != _nayruRecord.Room ||
            !_rooms.SaveData.HasRoomFlag(
                group, room.Id, (byte)_nayruRecord.CompletionRoomFlag))
            return;
        Vector2 point = new(
            (_nayruRecord.PortalPosition & 0x0f) * OracleRoomData.MetatileSize + 8,
            (_nayruRecord.PortalPosition >> 4) * OracleRoomData.MetatileSize + 8);
        byte current = room.GetMetatile(point);
        if (current != _nayruRecord.PortalTile)
        {
            room.ReplaceMetatile(
                point, current, (byte)_nayruRecord.PortalTile, _animationTick());
            _roomView.QueueRedraw();
        }
    }

    private void Start(OracleRoomData room)
    {
        Cancel();
        _nayruRoom = room;
        _nayruAudienceMask = 0;
        _entities.RuntimeState.SetWramByte(0xcfde, 0);
        _nayruNoteSpawnCount = 0;
        _nayruLightningSpawnCount = 0;
        _portalController = PortalControllerState.Inactive;
        _nayruGhostRevealFlickerRemaining = 0;
        _ghostRiseCounter = -1;
        _nayruTrackLinkVeranFacing = false;
        _nayruTrackRalphVeranFacing = false;
        _nayruUpdateVeranFacingTarget = false;
        _nayruVeranFacingTarget = Vector2.Zero;
        _nayruNayruHeldVeranFacing = false;
        _nayruPossessionState = null;
        _nayruGhostRumbling = false;
        _impaRecoveryElapsed = -1;
        _ghostScript.Clear();
        _humanVeranScript.Clear();
        _ghostChargeTail.Clear();
        _nayruPossessionScript.Clear();
        _ralphPossessionScript.Clear();
        _nayruTravelScript.Clear();
        _vignetteOldManScript.Clear();
        _vignetteGirlScript.Clear();
        _vignetteGuyState.Clear();
        _vignetteGirlState.Clear();
        _nayruPortalMotion.Clear();
        _ghostChargeHidden = _ghostEmergencePending = false;
        _bearRunner.Clear();
        _bearTalked = false;
        ResetBirdConversation();
        _nayruTrackAftermathRalphFacing = false;
        _nayruVignetteIndex = -1;
        _nayruVignetteElapsed = 0;
        _nayruVignetteExclamationCount = 0;
        _nayruVignetteMonkeys.Clear();
        ClearAudienceScripts();
        _nayruStage = NayruStage.Crowd;
        _counter = 0;

        // $6b:$01 calls parseGivenObjectData while its own placed slot and
        // later placed variants are still reserved. The stream orders the seven
        // checked allocations; each child initializes at its own native visit.
        var program = NativeObjectStreamDatabase.For(AgesGameContent.AssetRoot);
        foreach (var actor in _entities.CreateNativeObjectStream(room.Group, room,
            program.Entry("nayruAndAnimalsInIntro"), EnemyPlacementContext.FromRuntime(_entities.RuntimeState),
            () => _rooms.SaveData.GetRoomFlags(room.Group, room.Id), typedPlacement: instruction =>
                new NativePlacementBinding(0, (_, _) => [_nayruActors.CreateIntroPlacement(instruction, InitializeCrowdActor, UpdateCrowdActor, CrowdLogicalPosition, CrowdAlwaysUpdates, CaptureCrowdActorSlot)])))
            _entities.AddEntity(actor);
        _entities.RuntimeState.SetField("wInteractionIDToLoadExtraGfx", AgesInteractionId.Nayru);
    }

    private void InitializeCrowdActor(string name, NpcCharacter actor)
    {
        if (_nayruDatabase.AudienceCommands.TryGetValue(name, out var commands))
        {
            var binding = new ScriptActorBinding<NpcCharacter>(name);
            binding.Bind(actor);
            var runner = new CutsceneCommandRunner(this);
            runner.Start(commands);
            _audienceScripts.Add(name, (runner, binding));
        }
        if (name == "Nayru") _context.Sound.SetMusicVolume(3);
        if (name != "Bear") return;
        if (!_rooms.SaveData.HasRoomFlag(_nayruRecord.Group, _nayruRecord.Room, (byte)_nayruRecord.BearRoomFlag))
            actor.Position += Vector2.Down * 16.0f;
        _bearObjectPosition = OracleObjectMovement.Shared.PositionFromPixels(actor.Position);
    }

    private void UpdateCrowdActor(string name, NpcCharacter actor)
    {
        // Both actor scripts yield when they observe cfd0=$0f, then
        // select animation $02 on their following physical visit.
        if (actor.Active && _ghostReactionActors.Remove(name))
        {
            _nayruActors.SetAnimation(name, 2);
            return;
        }
        if (name == "Nayru" && actor.Active)
        {
            if (_nayruPossessionAnimationPending)
            {
                // @substate0 installs the script on the signal-$09 visit;
                // nayruScript00_part1 starts on the following handler visit.
                _nayruPossessionAnimationPending = false;
                _nayruActors.SetAnimation("Nayru", 2);
            }
            else UpdateNayruSingingNotes(actor);
        }
        if (name == "Bird" && actor.Active &&
            _nayruStage is >= NayruStage.Crowd and <= NayruStage.TriggerPostText)
        {
            // bird_runSubid0 continues its own script while other audience
            // scripts are running. Enabled bit 7 admits its actual slot in text.
            actor.PushPlayerAwayAndUpdateDrawPriority(_player);
            if (_birdRunner.Active) UpdateBirdConversation(actor);
        }
        if (_nayruStage == NayruStage.Crowd && actor.Active &&
            _audienceScripts.TryGetValue(name, out var script))
            script.Runner.AdvanceFrame();
    }

    private TasNpcSlotSnapshot? CaptureCrowdActorSlot(string name, NpcCharacter actor)
    {
        if (name != "Nayru" || !_nayruPortalMotion.Active) return null;
        return new(1, OracleObjectPosition.FromPixels(actor.Position), true,
            ZFixed: _nayruPortalMotion.ZFixed,
            Counter1: _nayruPortalMotion.Substate == 8 ? _nayruTravelScript.Counter1 : _nayruPortalMotion.Counter1,
            Substate: _nayruPortalMotion.Substate);
    }

    private bool CrowdAlwaysUpdates(string name) => name == "Bird" && _birdAlwaysUpdates;

    private OracleObjectPosition CrowdLogicalPosition(string name, NpcCharacter actor)
    {
        if (_nayruFleeingAudience.Find(state => ReferenceEquals(state.Actor, actor)) is { } fleeing)
            return fleeing.Position;
        // The script's native Y fraction survives the stopped, singing,
        // and waiting substates until ownership passes to the escape handler.
        if (name == "Bear")
            return _bearObjectPosition;
        return OracleObjectPosition.FromPixels(actor.Position);
    }

    private void ClearAudienceScripts()
    {
        foreach (var (runner, binding) in _audienceScripts.Values)
        {
            runner.Clear();
            binding.Clear();
        }
        _audienceScripts.Clear();
        _ghostReactionActors.Clear();
        _monkeyTalkDirection = 0;
    }

    internal NativeLogicOnlyRoomEntity CreateCrowdController(OracleRoomData room, NativeObjectInstruction source) =>
        new(NpcCharacter.CreateLogicOnly(room, source), _entities.RuntimeState, _player, (entity, _) =>
        {
            if (!IntroCompleted) Start(room);
            entity.Delete();
        });

    internal NativeLogicOnlyRoomEntity CreateRetiringRalph(NpcRecord record, OracleRoomData room) =>
        new(NpcCharacter.CreateLogicOnly(room.Group, room.Id, record.Id, record.SubId,
            new Vector2(record.X, record.Y), room.AssetRoot, record.Var03), _entities.RuntimeState, _player,
            (entity, _) => entity.Delete())
        {
            InitializationGraphics = () => InteractionGraphicsHeaders.For(room.AssetRoot).Get(record.Id, record.SubId)
        };

    internal bool TryInteractNpc(NpcCharacter npc)
    {
        if (_nayruStage != NayruStage.Crowd)
            return false;
        string? name = _nayruActors.NameOf(npc);
        if (name is null)
            return false;

        int bit = name switch
        {
            "Bird" => 0x01,
            "Rabbit" => 0x02,
            "Boy" => 0x04,
            "Monkey" => 0x08,
            "Bear" => 0x10,
            _ => 0
        };
        if (bit == 0)
            return false;
        if (name == "Bird")
        {
            if (!_birdRunner.Active)
                _birdRunner.Start(_nayruDatabase.BirdCommands);
            if (_birdRunner.CurrentCommand is CutsceneCheckAButtonCommand)
                _birdTalked = true;
            return true;
        }
        // bearSubid00Script_part1 jumps straight to @alreadyMovedDown on
        // room flag $80; repeat conversations neither set cfde nor move him.
        if (name == "Bear" && _rooms.SaveData.HasRoomFlag(
            _nayruRecord.Group, _nayruRecord.Room, (byte)_nayruRecord.BearRoomFlag))
        {
            _bearTalked = true;
            _bearRunner.Start(_nayruDatabase.BearCommands,
                _nayruDatabase.BearCommands.ToList().FindIndex(command => command is CutsceneCheckAButtonCommand));
            _nayruStage = NayruStage.BearLead;
            return true;
        }
        if (_audienceScripts.TryGetValue(name, out var audience))
        {
            audience.Binding.QueueButton(npc);
            return true;
        }

        if (name != "Bear") return false;
        MarkAudience(name, bit);
        if (_nayruAudienceMask != 0x1f)
        {
            ShowNayruText(0x5702);
            return true;
        }

        _nayruStage = NayruStage.BearLead;
        _bearRunner.Start(_nayruDatabase.BearCommands);
        return true;
    }

    private void MarkAudience(string name, int mask)
    {
        _nayruAudienceMask |= mask;
        _entities.RuntimeState.SetWramByte(0xcfde, (byte)_nayruAudienceMask);
        Observe("AudienceMask", name, _nayruAudienceMask);
    }

    public bool OwnsUpdatesOf(IRoomEvent other) => ReferenceEquals(other, _impaEvent);

    public void ReleaseOutgoingActors(int group, OracleRoomData room)
    {
        // $6b:$01 rebuilds its dynamic list on entry. Release the outgoing
        // list before following Impa transfers; the scroll owns its nodes.
        if (HasState && !Matches(group, room))
            Cancel(deactivateActors: false);
    }

    internal NativeLogicOnlyRoomEntity CreateMusicOverride(OracleRoomData room, NativeObjectInstruction source) =>
        new(NpcCharacter.CreateLogicOnly(room, source), _entities.RuntimeState, _player, (entity, _) =>
        {
            // playNayruMusic.s: a one-visit interaction, even when the intro is completed.
            if (!_rooms.SaveData.HasGlobalFlag(GlobalFlag.IntroDone))
            {
                _context.Sound.PlayMusicIfChanged(SoundId.MusNayru);
                _context.Sound.SetMusicVolume(2);
            }
            entity.Delete();
        });

    // nayruSingingCutsceneHandler calls its state before deciding whether
    // updateAllObjects is admitted. States 2 and 3 omit the entire pass.
    internal bool SingingControllerActive => _nayruStage is NayruStage.SingingSetup or
        NayruStage.SingingFadeIn or NayruStage.Singing or NayruStage.SingingFadeOut or NayruStage.SingingRestoreRoom;
    public bool SkipsObjectUpdate => _nayruStage is NayruStage.SingingFadeIn or
        NayruStage.Singing or NayruStage.SingingFadeOut or NayruStage.SingingRestoreRoom;

    internal void AdvanceBeforeObjects()
    {
        switch (_nayruStage)
        {
            case NayruStage.SingingSetup:
                BeginNayruSingingScreen();
                UpdateNayruSingingFade(fadeIn: true);
                break;
            case NayruStage.SingingFadeIn:
                UpdateNayruSingingFade(fadeIn: true);
                break;
            case NayruStage.Singing:
                UpdateNayruSingingFrame();
                break;
            case NayruStage.SingingFadeOut:
                UpdateNayruSingingFade(fadeIn: false);
                break;
            case NayruStage.Script:
                AdvancePortalController();
                break;
            case NayruStage.SingingRestoreRoom:
                // native state3 restores graphics and visibility, then enters
                // state4; that same update resumes the ordinary object pass.
                EndNayruSingingScreen();
                break;
        }
    }

    public void UpdateFrame()
    {
        if (SingingControllerActive) return;
        // The audience's interactionAnimateAsNpc resolves contacts after
        // Link moves; blocking his destination would cancel corner slides.
        if (_nayruStage == NayruStage.Crowd)
        {
            foreach (string name in AudienceContactOrder)
                if (_nayruActors.TryGetActive(name, out NpcCharacter audience))
                    audience.PushPlayerAwayAndUpdateDrawPriority(_player);
        }
        UpdateNayruFleeingAudience();
        UpdateNayruAmbientActors();
        UpdateNayruEffects();
        UpdateNayruRalphSword();
        // treasure.s grabMode1 retains the pickup at Link's hand. The shared
        // visual's chest-only SPEED_40 rise does not run for this gift.
        switch (_nayruStage)
        {
            case NayruStage.Crowd:
                if (!_context.DialogueOpen &&
                    _player.Position.X >= _nayruRecord.TriggerX &&
                    _player.Position.Y < _nayruRecord.TriggerY)
                    BeginNayruTrigger();
                break;
            case NayruStage.BearLead:
                if (!_entities.InitializedInteractionUpdatesAllowed)
                    break;
                _bearRunner.AdvanceFrame();
                if (!_context.DialogueOpen && !_bearTalked &&
                    _bearRunner.CurrentCommand is CutsceneCheckAButtonCommand)
                    _nayruStage = NayruStage.Crowd;
                break;
            case NayruStage.TriggerDelay:
                if (--_counter == 0)
                {
                    ShowNayruText(0x5706);
                    _nayruStage = NayruStage.TriggerText;
                }
                break;
            case NayruStage.TriggerText:
                if (!_context.DialogueOpen)
                {
                    _counter = _nayruRecord.PostBearTextFrames;
                    _nayruStage = NayruStage.TriggerPostText;
                }
                break;
            case NayruStage.TriggerPostText:
                if (--_counter == 0)
                    _nayruStage = NayruStage.SingingRequested;
                break;
            case NayruStage.SingingRequested:
                // native controller state 0 plays the sound and still runs room objects.
                _context.Sound.PlaySound(SoundId.SndCloseMenu);
                _nayruStage = NayruStage.SingingSetup;
                break;
            case NayruStage.Script:
                UpdateNayruTimeline();
                break;
        }
    }

    public void UpdateDuringDialogueFrame()
    {
        // an earlier interaction may open text after this pass was admitted.
        // Native fleeing handlers still run; their scripts have separate gates.
        UpdateNayruFleeingAudience();
        if (_nayruVignetteIndex == 2) _stoneChildVignette?.AdvanceFrame();
        if (_nayruStage == NayruStage.Script)
        {
            // @beginFollowingLink set enabled bit 7 on Impa. The later
            // clearFollowingLinkObject at substate $0d clears only the global
            // follower slot, so impaAnimateAndRunScript continues its
            // interactionAnimateBasedOnSpeed call under the intro textboxes.
            if (_nayruActors.TryGetActive("Impa", out NpcCharacter impa))
                impa.AdvanceAnimationUpdates(1);

            // INTERAC_GHOST_VERAN $3e:$00 sets enabled bit 7 in @subid0Init.
            // runVeranGhostSubid0 therefore continues its leading
            // interactionAnimate call while the coordinated script is stopped
            // by wTextIsActive.
            if (_nayruActors.TryGetActive("GhostVeran", out NpcCharacter ghost))
                ghost.AdvanceAnimationUpdates(1);
        }
        UpdateNativeGhostAppearance();

    }

    private void ResetBirdConversation()
    {
        _birdRunner.Clear();
        _birdTalked = _birdAlwaysUpdates = _birdHopping = false;
        _birdTalkZ = _birdTalkDirection = 0;
        // bird initialization installs its next hop speed even while var37 is clear.
        _birdTalkSpeedZ = -0xc0;
    }

    private void UpdateBirdConversation(NpcCharacter bird)
    {
        // bird_runSubid0 moves an already hopping bird before running the script.
        if (_birdHopping) AdvanceBirdConversationHop(bird);
        _birdRunner.AdvanceFrame();
    }

    private void AdvanceBirdConversationHop(NpcCharacter bird)
    {
        if (OracleObjectMath.UpdateSpeedZ(ref _birdTalkZ, ref _birdTalkSpeedZ, 0x20))
            _birdTalkSpeedZ = -0xc0;
        bird.SetScriptDrawOffset(new Vector2(0, _birdTalkZ / 256.0f));
    }

    private void BeginNayruTrigger()
    {
        _player.BeginCutsceneControl(owner: this);
        _linkCutsceneInitializationPending = true;
        _counter = _nayruRecord.BearDelayFrames;
        _nayruStage = NayruStage.TriggerDelay;
    }

    private void BeginNayruSingingScreen()
    {
        // The native singing controller skips the object pass itself.
        // Preserve each actor's own animation rate/cursor across that pause.
        _nayruSingingScreen = new NayruSingingScreen(_nayruDatabase);
        _nayruInterfaceLayer.AddChild(_nayruSingingScreen);
        EventResources.CaptureFullScreenFade();
        _nayruHud.Visible = false;
        _player.Visible = false;
        _nayruFade.Color = Colors.White;
        _counter = (int)InventoryMenuController.FastFadeFrames;
        _nayruStage = NayruStage.SingingFadeIn;
    }

    private void UpdateNayruSingingFade(bool fadeIn)
    {
        _counter--;
        float progress = 1.0f - _counter / InventoryMenuController.FastFadeFrames;
        _nayruFade.Color = new Color(1, 1, 1, fadeIn ? 1.0f - progress : progress);
        if (_counter != 0)
            return;
        if (fadeIn)
        {
            _nayruFade.Color = new Color(1, 1, 1, 0);
            _nayruSingingElapsed = 0;
            _nayruSingingScrollCounter = 0;
            _nayruStage = NayruStage.Singing;
            return;
        }

        _nayruStage = NayruStage.SingingRestoreRoom;
    }

    private void EndNayruSingingScreen()
    {
        _nayruFade.Color = Colors.White;
        _nayruSingingScreen?.QueueFree();
        _nayruSingingScreen = null;
        RestoreFadeAfterSinging();
        _nayruHud.Visible = true;
        _player.Visible = true;
        _entities.RuntimeState.SetWramByte(0xcfd0, 0x09);
        _linkRoomRestorePending = _roomRestoreFromSinging = true;
        BuildNayruScript();
        _nayruStage = NayruStage.Script;
    }

    private void UpdateNayruSingingFrame()
    {
        _nayruSingingElapsed++;
        if (_entities.FrameCounter % _nayruRecord.SingingScrollPeriod == 0 &&
            _nayruSingingScrollCounter < _nayruRecord.SingingScrollSteps)
        {
            _nayruSingingScrollCounter++;
            _nayruSingingScreen!.SetScrollX(_nayruSingingScrollCounter);
        }
        int remaining = _nayruRecord.SingingFrames - _nayruSingingElapsed;
        bool skip = remaining < _nayruRecord.SingingSkipWindow &&
            Input.IsActionJustPressed("attack");
        if (remaining > 0 && !skip)
            return;
        _context.Sound.PlaySound(SoundId.SndCloseMenu);
        _counter = (int)InventoryMenuController.FastFadeFrames;
        _nayruStage = NayruStage.SingingFadeOut;
        // state 2 installs fastFadeoutToWhite on the same update as the accepted A press.
        UpdateNayruSingingFade(fadeIn: false);
    }

    private void RestoreFadeAfterSinging() => EventResources.ReleaseFullScreenFade(restoreColor: false);

    private void BuildNayruScript() =>
        _commandRunner.Start(_nayruDatabase.Commands);

    private void UpdateNayruTimeline()
    {
        if (_nayruReturningRoom)
            _nayruReturningRoom = !_nayruRoomReturnFade.AdvanceOneUpdate();
        _commandRunner.AdvanceFrame();
        if (!_commandRunner.Active && _nayruStage == NayruStage.Script)
            FinishNayruIntro();
    }
    private Vector2 ActorPosition(string actor) => actor switch
    {
        "Player" => _player.Position,
        "Impa" => _impaEvent.PreciseActorPosition,
        _ => _nayruActors[actor].Position
    };

    private void SetActorPosition(
        string actor,
        Vector2 position,
        Vector2 delta,
        Vector2 movement)
    {
        if (actor == "Player")
        {
            throw UnsupportedCommand("move Link outside his native special-object phase");
        }
        else if (actor == "Impa")
        {
            _impaEvent.SetCutsceneActorPosition(position);
        }
        else
        {
            _nayruActors[actor].Position = position;
        }

    }

    private static Vector2I FacingForDelta(Vector2 delta) =>
        Mathf.Abs(delta.X) > Mathf.Abs(delta.Y)
            ? (delta.X > 0 ? Vector2I.Right : Vector2I.Left)
            : (delta.Y > 0 ? Vector2I.Down : Vector2I.Up);

    private static int AnimationForFacing(Vector2I facing)
    {
        if (facing == Vector2I.Up)
            return 0;
        if (facing == Vector2I.Right)
            return 1;
        if (facing == Vector2I.Down)
            return 2;
        return 3;
    }

    private static int DirectionMask(Vector2I facing)
    {
        if (facing == Vector2I.Up)
            return 0x01;
        if (facing == Vector2I.Right)
            return 0x02;
        if (facing == Vector2I.Down)
            return 0x04;
        return facing == Vector2I.Left ? 0x08 : 0;
    }

    private void SetLinkCutsceneFacing(Vector2I facing)
    {
        _player.Face(facing);
        if (_player.NativeCutsceneControlled)
            _player.SetNativeCutsceneAnimation(AnimationForFacing(facing));
    }

    private void SetupNayruPossessionScene()
    {
        // Impa substate $0d clears the follower slot only on cfd0=$09.
        bool followingImpa = _impaEvent.Following;
        Vector2 impaFraction = followingImpa
            ? _impaEvent.PreciseActorPosition - OracleObjectMath.ToPixelPosition(_impaEvent.PreciseActorPosition)
            : Vector2.Zero;
        _impaEvent.StopFollowing();
        if (_roomRestoreFromSinging)
        {
            _roomRestoreFromSinging = false;
            _nayruPossessionAnimationPending = true;
        }
        else
        {
            // Explicit reconstruction of the initialized possession scene.
            _player.SetNativeCutsceneCoordinates(0x30, 0x78);
            SetLinkCutsceneFacing(Vector2I.Right);
            _nayruActors.SetAnimation("Nayru", 2);
        }
        _nayruActors["Nayru"].Position = new Vector2(0x78, 0x18);
        _nayruActors["Nayru"].SetScriptPaletteOverride(null);
        _nayruActors["Ralph"].Position = new Vector2(0x88, 0x30);
        _nayruActors.SetAnimation("Ralph", 3);
        if (_impa is null || !_impa.Active)
        {
            _impa = _nayruActors.Spawn(
                "AftermathImpa", "Impa", new Vector2(0x38, 0x68));
            _impa.SetSpritePalette(_impaDatabase.PossessedPalette);
        }
        else
        {
            _nayruActors.Register("Impa", _impa);
            _impaEvent.SetCutsceneActorPosition(new Vector2(0x38, 0x68) + impaFraction);
        }
        // substate $0d resolves relative priority before the coordinate-high
        // handoff. The next script substate does not update that priority.
        if (followingImpa)
        {
            _impa.SetFixedDrawPriority(_impa.ZIndex, withTerrainEffects: true);
            _impaEvent.BeginPossessionAnimation(_nayruActors.AnimationSource("Impa", 2));
        }
        else
        {
            // A newly reconstructed possession actor starts in its script pose.
            _nayruActors.SetAnimation("Impa", 2);
        }
        _impa.SetBlocksLink(false);
    }

    private void AlarmNayruAudience()
    {
        _nayruActors.SetAnimation("Bear", 2);
        // bear's common interactionAnimateAsNpc and shocked substate both
        // advance animation, just as the boy's pair of calls does.
        _nayruActors["Bear"].SetAnimationRate(2.0f);
        _nayruActors.SetAnimation("Monkey", 6);
        _nayruActors.SetAnimation("Rabbit", 2);
        _nayruActors.SetAnimation("Boy", 2);
        // boyRunSubid00 calls interactionAnimate once before its substate
        // dispatch and a second time in shocked substate $01.
        _nayruActors["Boy"].SetAnimationRate(2.0f);
        _nayruActors.SetAnimation("Bird", 1);
    }

    private void BeginNayruAudienceEscape()
    {
        _entities.RuntimeState.SetWramByte(0xcfd0, 0x10);
        _nayruFleeingAudience.Clear();
        AddFlee("Bear");
        AddFlee("Monkey");
        AddFlee("Rabbit");
        AddFlee("Boy");
        AddFlee("Bird");
    }

    private void AddFlee(string actor)
    {
        FleeRecord record = _nayruDatabase.Flee(actor);
        if (record.WaitAnimation >= 0)
            _nayruActors.SetAnimation(actor, record.WaitAnimation);
        NpcCharacter npc = _nayruActors[actor];
        npc.SetAnimationRate(record.WaitAnimationUpdates);
        _nayruFleeingAudience.Add(new FleeingAudience(npc, record, CrowdLogicalPosition(actor, npc)));
    }

    private void UpdateNayruFleeingAudience()
    {
        if (!_entities.InitializedInteractionUpdatesAllowed)
            return;
        foreach (FleeingAudience fleeing in _nayruFleeingAudience)
        {
            if (!fleeing.Actor.Active)
                continue;
            if (!fleeing.Escaping)
            {
                if (fleeing.Record.WaitForLanding)
                {
                    if (!UpdateAudienceJump(fleeing, fleeing.Record.WaitJumpSpeedZ,
                        fleeing.Record.WaitGravity, fleeing.Record.RepeatWaitJump))
                        continue;
                }
                else if (fleeing.Delay > 0)
                {
                    // native delay-zero setup skips the wait-hop update.
                    if (--fleeing.Delay > 0)
                    {
                        UpdateAudienceJump(fleeing, fleeing.Record.WaitJumpSpeedZ,
                            fleeing.Record.WaitGravity, fleeing.Record.RepeatWaitJump);
                        continue;
                    }
                }
                BeginAudienceEscape(fleeing);
                continue;
            }
            Vector2 screen = OracleObjectMath.NormalizeSourceScreenPosition(
                _transitions.WorldToGameplayScreen(fleeing.Position.PixelPosition));
            if (!OracleObjectMath.IsInsideOriginalScreenBoundary(screen))
            {
                fleeing.Actor.SetActive(false);
                if (fleeing.Record.Actor == "Monkey")
                    _entities.RuntimeState.SetWramByte(AgesWramAddress.wLoadedTreeGfxIndex, 1);
                if (fleeing.Record.Actor == "Boy")
                    Observe("BoyEscaped", "Boy");
                continue;
            }
            // monkey/Rabbit restart a hop instead of moving on landing.
            if (fleeing.Record.EscapeJumpSpeedZ != 0 &&
                UpdateAudienceJump(fleeing, fleeing.Record.EscapeJumpSpeedZ,
                    fleeing.Record.EscapeGravity, fleeing.Record.RepeatEscapeJump) &&
                fleeing.Record.RepeatEscapeJump)
            {
                _nayruActors.SetAnimation(fleeing.Record.Actor, fleeing.Record.EscapeAnimation);
                continue;
            }
            fleeing.Position = NativeObjectMovement.ApplySpeed(
                _entities.RuntimeState, fleeing.Position, fleeing.Record.SpeedRaw, fleeing.Record.Angle);
            fleeing.Actor.Position = fleeing.Position.PixelPosition;
        }
    }

    private void BeginAudienceEscape(FleeingAudience fleeing)
    {
        fleeing.Escaping = true;
        fleeing.Actor.SetAnimationRate(fleeing.Record.EscapeAnimationUpdates);
        if (fleeing.Record.ClearEscapeZHigh)
            fleeing.ZFixed &= 0xff;
        if (fleeing.Record.EscapeJumpSpeedZ != 0)
            fleeing.SpeedZ = fleeing.Record.EscapeJumpSpeedZ;
        fleeing.Actor.SetScriptDrawOffset(new Vector2(0, fleeing.ZFixed >> 8));
        if (fleeing.Record.InitialEscapeAnimation.Length != 0)
            fleeing.Actor.SetScriptAnimation(fleeing.Record.InitialEscapeAnimation);
        else
            _nayruActors.SetAnimation(fleeing.Record.Actor, fleeing.Record.EscapeAnimation);
        if (fleeing.Record.Actor == "Boy")
            Observe("BoyEscapeStarted", "Boy");
    }

    private bool UpdateAudienceJump(
        FleeingAudience fleeing,
        int initialSpeedZ,
        int gravity,
        bool repeat)
    {
        if (initialSpeedZ == 0)
            return true;
        if (!OracleObjectMath.UpdateSpeedZ(
            ref fleeing.ZFixed,
            ref fleeing.SpeedZ,
            gravity))
        {
            fleeing.Actor.SetScriptDrawOffset(new Vector2(0, fleeing.ZFixed >> 8));
            Observe("AudienceAirborne", fleeing.Record.Actor);
            return false;
        }
        fleeing.Actor.SetScriptDrawOffset(Vector2.Zero);
        if (repeat)
            fleeing.SpeedZ = initialSpeedZ;
        return true;
    }

    private void UpdateNayruSingingNotes(NpcCharacter nayru)
    {
        if (_nayruStage is < NayruStage.Crowd or > NayruStage.TriggerPostText)
            return;

        // nayru.s @createMusicNotes clears animParameter before attempting
        // the allocation. Reuse the same native animation latch as ordinary NPCs.
        int parameter = nayru.ConsumeAnimationParameter();
        if (parameter != 0)
        {
            float xOffset = parameter == 1 ? -6.0f : 8.0f;
            Vector2 origin = nayru.Position + new Vector2(xOffset, -4);
            var note = FloatingMusicNoteRoomEntity.Spawn(_entities, origin, parameter == 1,
                $"NayruIntroEffect_MusicNote{_nayruNoteSpawnCount}");
            if (note is null) return;
            _singingNotes.Add((note, origin, parameter == 1));
            _nayruNoteSpawnCount++;
            Observe("NoteSpawn", "Nayru", _nayruNoteSpawnCount);
        }
    }

    private void UpdateNayruEffects()
    {
        // Floating images own their native initialization, update and deletion.
        // This observer records movement for the event validation, not simulation.
        for (int index = _singingNotes.Count - 1; index >= 0; index--)
        {
            var (note, origin, left) = _singingNotes[index];
            if (note.Finished)
            {
                _singingNotes.RemoveAt(index);
                continue;
            }
            Vector2 position = note.PrecisePosition;
            if (position.Y < origin.Y && (left ? position.X < origin.X : position.X > origin.X))
                Observe("NoteMotion", note.Node.Name.ToString(), left ? 1 : 2);
        }
        for (int index = _nayruEffects.Count - 1; index >= 0; index--)
        {
            TimedNayruEffect effect = _nayruEffects[index];
            if (effect.SoundPending)
            {
                effect.SoundPending = false;
                _context.Sound.PlaySound(effect.SoundId);
            }
            effect.Actor.Position += effect.Velocity;
            effect.Remaining--;
            if (effect.Remaining > 0)
                continue;
            effect.Actor.SetActive(false);
            _nayruEffects.RemoveAt(index);
        }
    }

    private void UpdateNayruAmbientActors()
    {
        UpdateNayruVignette();
        if (_impaCollapsePending && _nayruActors["Impa"].CurrentAnimationParameter == 0)
        {
            NpcCharacter impa = _nayruActors["Impa"];
            // impaLoadCollapsedGraphic changes OAM tile base in place, then
            // substate $10 stops animating. Preserve the existing interaction,
            // animation cursor, position, and native slot.
            int sourceOffset = ((impa.SourceGraphicsWidth + 127) / 128) * 0x200;
            impa.AppendScriptGraphics("spr_impafainted");
            impa.SetGraphicsSourceOffset(sourceOffset);
            impa.SetAnimationRate(0);
            impa.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(0xc2), withTerrainEffects: true);
            _nayruActors.Register("CollapsedImpa", impa);
            if (impa.CurrentAnimationOpaquePixels > 0)
                Observe("CollapsedImpaRendered", "CollapsedImpa", position: impa.Position);
            _impaCollapsePending = false;
        }
        if (_aftermathPaletteElapsed >= 0)
        {
            int elapsed = ++_aftermathPaletteElapsed;
            _nayruRoom!.SetTemporaryBackgroundPalette(_nayruDatabase.DarkBackgroundPalettes,
                1.0f - Mathf.Min(16, (elapsed + 1) / 2) / 16.0f);
            if (elapsed == 32)
                _aftermathPaletteElapsed = -1;
        }

        // runVeranGhostSubid0 emits SND_RUMBLE2 on global 16-update
        // boundaries while cfd0 remains $12, from the pre-charge threat
        // through the slow backward movement.
        if (_nayruGhostRumbling)
            UpdateGhostRumble();
        if (_impaRecoveryElapsed >= 0)
        {
            _impaRecoveryElapsed++;
            // impaSubid1: signal observation, 59 nonzero counter updates,
            // zero update, then impaScript1's initial wait 120.
            if (_impaRecoveryElapsed is >= 2 and <= 60 &&
                _nayruActors.TryGetActive("AftermathImpaCollapsed", out NpcCharacter wakingImpa))
                wakingImpa.Position = new Vector2(0x38 + (_entities.NextRandomValue() & 1) - 1, 0x68);
        }

        bool ghostScriptReady = _ghostRiseCounter == 0;
        UpdateNativeGhostAppearance();

        _ghostChargeTail.AdvanceFrame();
        if (_ghostEmergencePending)
        {
            _ghostEmergencePending = false;
            StartGhostVeranEmergence();
        }
        else _ghostScript.AdvanceFrame();
        // Human Veran owns his own interactionRunScript counter and
        // textbox admission; the ghost script waits for his WRAM signal.
        _humanVeranScript.AdvanceFrame();
        UpdateNayruPossessionRecovery();

        // runVeranGhostSubid0 writes its integer YX position to cfd5/cfd6
        // before advancing the flight script. Link and Ralph read that cached
        // position independently; neither faces the live object directly.
        if (_nayruUpdateVeranFacingTarget && ghostScriptReady && !_nayruGhostRumbling &&
            _nayruActors.TryGetActive("GhostVeran", out NpcCharacter trackedGhost))
        {
            _nayruVeranFacingTarget = OracleObjectMath.ToPixelPosition(trackedGhost.Position);
            if (_nayruActors.TryGetValue("Nayru", out _) &&
                !_nayruActors.IsUsingAnimation("Nayru", 2))
            {
                _nayruNayruHeldVeranFacing = false;
            }
        }
        if (_nayruTrackRalphVeranFacing && (_entities.FrameCounter & 15) == 0 &&
            _nayruActors.TryGetActive("Ralph", out NpcCharacter trackingRalph))
        {
            Vector2I facing = RoomEventResources.DirectionToward(
                trackingRalph.Position, _nayruVeranFacingTarget);
            if (facing != Vector2I.Zero)
            {
                // turnToFaceSomethingAtInterval compares the retained
                // direction before calling interactionSetAnimation.
                _nayruActors.SetAnimationIfChanged("Ralph", AnimationForFacing(facing));
                Observe("RalphVeranFacing", "Ralph", DirectionMask(facing));
            }
        }

        // linkCutscene4 reads Ralph's cfd5/cfd6 position every eight updates
        // until his subid $02 script signals cfd0=$20 and deletes itself.
        if (_nayruTrackAftermathRalphFacing &&
            (_entities.FrameCounter & 7) == 0 &&
            _nayruActors.TryGetActive(
                "AftermathRalph", out NpcCharacter aftermathRalph))
        {
            Vector2I facing = RoomEventResources.DirectionToward(
                _player.Position, aftermathRalph.Position);
            if (_player.FacingVector != facing) SetLinkCutsceneFacing(facing);
            Observe("AftermathRalphFacing", "Player", DirectionMask(facing));
        }

    }

    private void UpdateNayruVignette()
    {
        if (_nayruVignetteIndex < 0)
            return;
        if (_vignetteLoadedThisUpdate)
        {
            _vignetteLoadedThisUpdate = false;
            return; // the load update initializes the new actors.
        }
        _nayruVignetteElapsed++;
        switch (_nayruVignetteIndex)
        {
            case 1:
                UpdateNayruMonkeyVignette();
                break;
            case 2:
                UpdateNayruStoneChildVignette();
                break;
        }
    }

    private void InitializeLightningVillager(NpcCharacter actor)
    {
        actor.SetAnimationRate(0);
    }

    private void UpdateLightningVillager(NpcCharacter actor, LightningVillagerState state, bool girl)
    {
        int signal = _entities.RuntimeState.ReadWramByte(0xcfd1);
        switch (state.Substate)
        {
            case 0:
                if (signal != 2) { actor.AdvanceAnimationUpdates(1); return; }
                state.Substate = 1;
                state.AnchorX = (byte)actor.Position.X;
                if (!girl) state.Counter1 = 60;
                return;
            case 1:
                // interactionOscillateXRandomly writes only the high X byte.
                var position = OracleObjectPosition.FromPixels(actor.Position);
                int x = state.AnchorX + (_entities.NextRandomValue() & 1) - 1;
                actor.Position = new OracleObjectPosition(position.YFixed,
                    (ushort)((x << 8) | (position.XFixed & 0xff))).PrecisePosition;
                if (signal != (girl ? 4 : 3)) return;
                state.Substate = 2;
                state.Counter1 = girl ? 30 : 16;
                if (!girl) SpawnNayruLightning(OracleObjectMath.ToPixelPosition(actor.Position), _nayruDatabase.LightningVillagerSubId);
                return;
            case 2:
                if (--state.Counter1 != 0) return;
                if (!girl)
                {
                    _entities.RuntimeState.SetWramByte(0xcfd1, 4);
                    actor.SetActive(false);
                    return;
                }
                state.SpeedZ = -0x1c0;
                state.Substate = 3;
                _context.Sound.PlaySound(SoundId.SndJump);
                return;
            case 3:
                bool landed = OracleObjectMath.UpdateSpeedZ(ref state.ZFixed, ref state.SpeedZ, 0x20);
                actor.SetScriptDrawOffset(new Vector2(0, state.ZFixed / 256.0f));
                if (!landed)
                {
                    Observe("VignetteGirlJump", "VignetteGirl", state.ZFixed);
                    return;
                }
                state.Substate = 4;
                _vignetteGirlScript.Start(actor);
                return;
            case 4:
                actor.AdvanceAnimationUpdates(2);
                Vector2 before = actor.Position;
                _vignetteGirlScript.AdvanceFrame();
                if (actor.Position != before)
                    Observe("VignetteMovement", "VignetteGirl", 0);
                return;
            default: throw new InvalidOperationException($"Unexpected lightning villager substate {state.Substate}.");
        }
    }

    private TasNpcSlotSnapshot CaptureLightningVillager(NpcCharacter actor, LightningVillagerState state, bool girl) =>
        new(1, OracleObjectPosition.FromPixels(actor.Position), true, state.ZFixed,
            state.Substate == 4 && girl ? _vignetteGirlScript.Counter1 : state.Counter1, state.Substate);

    private void InitializeVignetteOldMan(NpcCharacter actor)
    {
        actor.SetAnimationRate(0);
        _vignetteOldManScript.Start(actor);
        _vignetteOldManScript.AdvanceFrame();
    }

    private void UpdateVignetteOldMan(NpcCharacter actor)
    {
        _vignetteOldManScript.AdvanceFrame();
        actor.AdvanceAnimationUpdates(1);
    }

    private void UpdateNayruMonkeyVignette()
    {
        int frame = _nayruVignetteElapsed;
        foreach (NayruVignetteMonkeyState state in _nayruVignetteMonkeys)
        {
            if (!state.Actor.Active)
                continue;
            int index = state.Record.Index;
            int stoneFrame = index switch
            {
                0 or 1 or 2 or 4 => state.Record.StoneCounter + state.StartupDelay,
                5 => 300,
                8 => 450,
                _ => state.Record.StoneCounter
            };

            if (!state.Stone && frame < stoneFrame)
            {
                if (index is 0 or 1 or 2 or 4 && frame > state.StartupDelay)
                    UpdateNayruVignetteMonkeyHop(state);
                else if (index == 8)
                    UpdateNayruVignetteMonkeyEight(state, frame);
                else if (index == 9)
                    UpdateNayruVignetteMonkeyNine(state, frame);
            }
            if (index == 5 && frame == 120)
                SpawnNayruExclamation(state.Actor.Position + new Vector2(-8, -13), 90);
            if (index == 8 && frame == 180)
                SpawnNayruExclamation(state.Actor.Position + new Vector2(-8, -13), 60);

            if (!state.Stone && frame == stoneFrame)
            {
                state.Stone = true;
                state.Actor.SetAnimationRate(0.0f);
                state.Actor.SetScriptDrawOffset(Vector2.Zero);
                state.Actor.SetScriptPaletteOverride(_nayruDatabase.StoneSpritePalette);
                _context.Sound.PlaySound(SoundId.SndClink);
                Observe("VignetteMonkeyStone", state.Actor.Name.ToString());
            }
            if (!state.Stone)
                continue;

            int flickerFrame = stoneFrame + (index == 9 ? 60 : 61);
            if (frame >= flickerFrame)
            {
                state.Actor.SetScriptVisible((_entities.FrameCounter & 1) != 0);
                Observe("VignetteMonkeyFlicker", state.Actor.Name.ToString());
            }
            if (index == 8)
            {
                if (frame >= 570)
                    state.Actor.SetScriptVisible(false);
                if (frame >= 600)
                {
                    _entities.RuntimeState.SetWramByte(0xcfdf, 0xff);
                    state.Actor.SetActive(false);
                }
            }
            else if (frame >= stoneFrame + (index == 9 ? 119 : 120))
            {
                state.Actor.SetActive(false);
            }
        }
    }

    private void UpdateNayruVignetteMonkeyHop(NayruVignetteMonkeyState state)
    {
        if (!OracleObjectMath.UpdateSpeedZ(
            ref state.ZFixed,
            ref state.SpeedZ,
            0x10))
        {
            state.Actor.SetScriptDrawOffset(new Vector2(0, state.ZFixed / 256.0f));
            Observe("VignetteMonkeyHop", state.Actor.Name.ToString());
            return;
        }
        state.SpeedZ = state.JumpSpeedZ;
        state.Actor.SetScriptDrawOffset(Vector2.Zero);
    }

    private void UpdateNayruVignetteMonkeyEight(
        NayruVignetteMonkeyState state,
        int frame)
    {
        if (frame < 180)
        {
            state.Actor.SetAnimationRate((_entities.FrameCounter & 1) == 0 ? 1.0f : 0.0f);
            return;
        }
        state.Actor.SetAnimationRate(0.0f);
        if (frame >= 270 && (_entities.FrameCounter & 0x0f) == 0)
        {
            state.Animation ^= 1;
            _nayruActors.SetAnimationIfChanged(
                $"VignetteMonkey{state.Record.Index}", state.Animation);
        }
    }

    private void UpdateNayruVignetteMonkeyNine(
        NayruVignetteMonkeyState state,
        int frame)
    {
        if (frame == 1)
        {
            state.SpeedZ = -0x100;
            // substate0 initializes speed/angle and returns without gravity.
            return;
        }
        int heightBand = (state.ZFixed >> 8) <= -4 ? 1 : 0;
        if (heightBand != state.HeightBand)
        {
            // monkeyCheckChangeAnimation advances the current directional
            // stream via animCounter=$01; it does not select animation 0/1.
            state.HeightBand = heightBand;
            state.Actor.SetAnimationCounter(1);
            state.Actor.AdvanceAnimationUpdates(1);
        }
        switch (state.MovementPhase)
        {
            case 0:
                if (!OracleObjectMath.UpdateSpeedZ(
                    ref state.ZFixed,
                    ref state.SpeedZ,
                    0x20))
                {
                    state.Actor.SetScriptDrawOffset(
                        new Vector2(0, state.ZFixed / 256.0f));
                    state.Actor.Position += Vector2.Right * state.Direction;
                    Observe("VignetteMonkeyHop", state.Actor.Name.ToString());
                    return;
                }
                state.Actor.SetScriptDrawOffset(Vector2.Zero);
                state.SpeedZ = -0x100;
                state.HopCount++;
                if (state.HopCount == 3)
                {
                    state.MovementPhase = 1;
                    state.MovementCounter = 16;
                }
                break;
            case 1:
                if (--state.MovementCounter == 0)
                {
                    state.Direction = -state.Direction;
                    SetVignetteMonkeyAnimation(state, state.Direction < 0 ? 3 : 8);
                    state.SpeedZ = -0x100;
                    state.MovementPhase = 2;
                    state.MovementCounter = 16;
                    Observe("VignetteMonkeyPacing", state.Actor.Name.ToString());
                }
                break;
            case 2:
                if (--state.MovementCounter == 0)
                {
                    state.HopCount = 0;
                    state.MovementPhase = 0;
                }
                break;
        }
    }

    private void SetVignetteMonkeyAnimation(NayruVignetteMonkeyState state, int animation)
    {
        if (state.Animation == animation)
            return;
        state.Animation = animation;
        _nayruActors.SetAnimationIfChanged(
            $"VignetteMonkey{state.Record.Index}", animation);
    }

    private void UpdateNayruStoneChildVignette() => _stoneChildVignette!.AdvanceFrame();

    private void SpawnNayruExclamation(Vector2 position, int duration)
    {
        string name = $"VignetteExclamation{_nayruVignetteExclamationCount}";
        NpcCharacter actor = _nayruActors.Spawn("Exclamation", name, position);
        ActorRecord record = _nayruDatabase.Actor("Exclamation");
        actor.SetScriptAnimation(record.Animation(record.InitialAnimation));
        actor.SetAnimationRate(1.0f);
        _nayruEffects.Add(new TimedNayruEffect(
            actor, duration, Vector2.Zero, SoundId.MusNone));
        _nayruVignetteExclamationCount++;
        Observe("VignetteExclamation", name, _nayruVignetteExclamationCount, position);
    }

    private void SpawnNayruLightning(Vector2 position, int? subId = null)
    {
        if (!_entities.PartSlotAvailable) return;
        var lightning = new LightningRoomEntity(_context, position, subId: subId, var03: 1);
        lightning.Node.Name = $"NayruIntroEffect_Lightning{_nayruLightningSpawnCount}";
        _entities.AddEntity(lightning);
        _nayruLightning.Add(lightning);
        _nayruLightningSpawnCount++;
        Observe("LightningSpawn", value: _nayruLightningSpawnCount, position: position);
    }

    private void AdvancePortalController()
    {
        // cutscene states 8–D run before updateAllObjects (also with text).
        // The palette thread precedes the main handler on every native visit.
        if (_portalController is PortalControllerState.VignetteFadeOut or PortalControllerState.VignetteFadeIn or
            PortalControllerState.VignetteReady or PortalControllerState.AftermathFadeIn)
            _transitions.AdvanceNativeWhiteFade();
        var memory = _entities.RuntimeState;
        switch (_portalController)
        {
            case PortalControllerState.WaitForRalph when memory.ReadWramByte(0xcfd0) == 0x18:
                _portalController = PortalControllerState.WaitForLightning;
                memory.SetWramByte(0xcfd2, 0);
                SpawnNayruLightning(new Vector2(0x28, 0x24), subId: 1);
                break;
            case PortalControllerState.WaitForLightning when memory.ReadWramByte(0xcfd2) != 0:
                ActivateNayruPortal();
                _portalController = PortalControllerState.Open;
                break;
            case PortalControllerState.Open when memory.ReadWramByte(0xcfd0) == 0x1d:
                memory.SetWramByte(0xcbb3, (byte)_nayruRecord.VignetteCaptionWait);
                _portalController = PortalControllerState.BeforeCaption;
                break;
            case PortalControllerState.BeforeCaption:
                if (!DecrementVignetteCounter()) break;
                memory.SetWramByte(0xcbb3, (byte)_nayruRecord.VignettePostCaptionWait);
                _portalController = PortalControllerState.CaptionHold;
                ShowNayruText(_nayruRecord.VignetteCaptionText);
                break;
            case PortalControllerState.CaptionHold:
                if (_context.DialogueOpen || !DecrementVignetteCounter()) break;
                memory.SetWramByte(0xcfde, 0);
                memory.SetWramByte(0xcfdf, 0);
                _portalController = PortalControllerState.VignetteFadeOut;
                _transitions.BeginNativeWhiteFade(true);
                break;
            case PortalControllerState.VignetteFadeOut when !_transitions.NativePaletteFadeActive:
                int scene = memory.ReadWramByte(0xcfde);
                if (scene == 3)
                {
                    _portalController = PortalControllerState.AftermathFadeIn;
                    BeginNayruAftermath();
                }
                else
                {
                    _portalController = PortalControllerState.VignetteFadeIn;
                    BeginNayruVignette(scene);
                    _vignetteLoadedThisUpdate = scene != 0;
                }
                _transitions.BeginNativeWhiteFade(false);
                break;
            case PortalControllerState.VignetteFadeIn when !_transitions.NativePaletteFadeActive:
                _portalController = PortalControllerState.VignetteReady;
                break;
            case PortalControllerState.VignetteReady when !_transitions.NativePaletteFadeActive &&
                memory.ReadWramByte(0xcfdf) == 0xff:
                // native state E clears the room-complete signal, advances the
                // object-set index, and starts the same palette thread for D/F.
                memory.SetWramByte(0xcfdf, 0);
                memory.SetWramByte(0xcfde, (byte)(memory.ReadWramByte(0xcfde) + 1));
                _portalController = PortalControllerState.VignetteFadeOut;
                _transitions.BeginNativeWhiteFade(true);
                break;
            case PortalControllerState.AftermathFadeIn when !_transitions.NativePaletteFadeActive:
                _portalController = PortalControllerState.AftermathReady;
                break;
        }
    }

    private bool DecrementVignetteCounter()
    {
        var memory = _entities.RuntimeState;
        byte counter = unchecked((byte)(memory.ReadWramByte(0xcbb3) - 1));
        memory.SetWramByte(0xcbb3, counter);
        return counter == 0;
    }

    private void SpawnGhostVeran()
    {
        // objectCreateInteractionWithSubid00 copies only the parent high
        // coordinate bytes. The fresh ghost slot starts with zero fractions.
        Vector2 position = OracleObjectMath.ToPixelPosition(_nayruActors["Impa"].Position);
        // Impa $31:$00 enters substate $0f in her normal palette/animation
        // $05. Its next animation-parameter check installs the collapsed GFX.
        _nayruActors["Impa"].SetScriptPaletteOverride(null);
        _nayruActors.SetAnimation("Impa", 5);
        _impaCollapsePending = true;
        // impaScript_revealPossession signals the two waiting scripts before
        // ending. Their checkmemoryeq yields, not an immediate pose reset.
        _entities.RuntimeState.SetWramByte(0xcfd0, 0x0f);
        _ghostReactionActors.Add("Nayru");
        _ghostReactionActors.Add("Ralph");
        NpcCharacter ghost = _nayruActors.Spawn("GhostVeran", "GhostVeran", position,
            diagnostics: CaptureGhostSlot);
        ghost.SetScriptAnimation(_nayruDatabase.Actor("GhostVeran").Animation(0));
        ghost.SetScriptVisible(true);
        ghost.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(0x83));
        // @subid0Init loads the page-relative Interaction.var38 byte.
        _nayruGhostRevealFlickerRemaining = _ghostRevealUpdates;
        _ghostRiseCounter = -1;
        _nayruVeranFacingTarget = OracleObjectMath.ToPixelPosition(position);
        _nayruUpdateVeranFacingTarget = true;
        _nayruNayruHeldVeranFacing =
            _nayruActors.IsUsingAnimation("Nayru", 2);
        // Impa substate $0e creates INTERAC_GHOST_VERAN and plays this on
        // the same object update.
        _context.Sound.PlaySound(SoundId.SndBossDead);
    }

    private TasNpcSlotSnapshot CaptureGhostSlot(NpcCharacter ghost)
    {
        // The reveal and rise retain the native counter1 directly. Later
        // flattened script portions do not yet retain the whole native
        // state, so leave those fields unknown until their owners do.
        int? substate = _nayruGhostRevealFlickerRemaining > 0 ? 0
            : _ghostRiseCounter > 0 ? 1 : _ghostChargeTail.Active ? 6
            : _ghostScript.Active ? 8 : _ghostChargeHidden ? 7 : null;
        int? counter = substate == 0 ? _nayruGhostRevealFlickerRemaining
            : substate == 1 ? _ghostRiseCounter : substate == 6 ? _ghostChargeTail.Counter1
            : substate == 7 ? 0 : null;
        Vector2 position = _ghostScript.Active ? _ghostScript.PrecisePosition : ghost.Position;
        return new(1, OracleObjectPosition.FromPixels(position), true,
            Counter1: counter, Substate: substate);
    }

    private void BeginGhostRumble()
    {
        _nayruGhostShakeBaseX = Mathf.FloorToInt(_nayruActors["GhostVeran"].Position.X);
        _nayruGhostRumbling = true;
        // The native state-six handler observes cfd0=$12 before its
        // script and randomizes X on that first visit, not one visit later.
        UpdateGhostRumble();
    }

    private void UpdateGhostRumble()
    {
        if ((_entities.FrameCounter & 0x0f) == 0)
            _context.Sound.PlaySound(SoundId.SndRumble2);
        NpcCharacter ghost = _nayruActors["GhostVeran"];
        float fraction = ghost.Position.X - Mathf.Floor(ghost.Position.X);
        int x = (_nayruGhostShakeBaseX + (_entities.NextRandomValue() & 3) - 2) & 0xff;
        ghost.Position = new Vector2(x + fraction, ghost.Position.Y);
    }

    private void BeginGhostCharge(int xHigh)
    {
        // writeobjectbyte xh leaves the retained low byte unchanged.
        // The next three source opcodes yield while the ghost still
        // rumbles, then cfd0=$13 stops it and starts the charge.
        NpcCharacter ghost = _nayruActors["GhostVeran"];
        ghost.Position = new Vector2(xHigh + ghost.Position.X - Mathf.Floor(ghost.Position.X), ghost.Position.Y);
        if (_nayruNayruHeldVeranFacing &&
            _nayruActors.IsUsingAnimation("Nayru", 2))
        {
            // nayruScript00_part1 never calls turnToFaceSomething. Its
            // explicit animation $02 is held while angle $00 moves backward.
            Observe("GhostTrackingPhase", "Nayru", 0x04);
        }
    }

    private void FinishGhostCharge()
    {
        // The native collision sound has already yielded while Nayru's
        // movement counter reached zero. Ghost writes $14 and enters wait60.
        _entities.RuntimeState.SetWramByte(0xcfd0, 0x14);
        _ghostChargeTail.Start(_nayruActors["GhostVeran"]);
        // writememory carries into wait60 on the same interaction visit.
        _ghostChargeTail.AdvanceFrame();
        if (_nayruActors.IsUsingAnimation("Nayru", 2))
            Observe("PostChargeFacing", "Nayru", 2);
    }

    private void BeginNayruPossessionRecovery()
    {
        NpcCharacter nayru = _nayruActors["Nayru"];
        NpcCharacter ralph = _nayruActors["Ralph"];
        // Cutscene state 7 publishes $15. Nayru retains her current
        // animation; Ralph's script leaves its facing loop for animation $00.
        _entities.RuntimeState.SetWramByte(0xcfd0, 0x15);
        _portalController = PortalControllerState.WaitForRalph;
        nayru.SetScriptPaletteOverride(null);
        _nayruTrackRalphVeranFacing = false;
        _ralphPossessionScript.Start(ralph);
        _ralphPossessionScript.AdvanceFrame();
        if (_nayruActors.IsUsingAnimation("Ralph", 0))
        {
            // cfd0=$15 exits @faceVeranGhost and selects animation $00.
            Observe("GhostTrackingPhase", "Ralph", 0x10);
        }
        _nayruPossessionState = new NayruPossessionState(ralph.Position);
        // Nayru's own checkmemoryeq sees the cutscene signal on this visit,
        // then the original script owns its wait and applyspeed counters.
        _nayruPossessionScript.Start(nayru);
        _nayruPossessionScript.AdvanceFrame();
    }

    private void UpdateNayruPossessionRecovery()
    {
        NayruPossessionState? state = _nayruPossessionState;
        if (state is null ||
            !_nayruActors.TryGetValue("Nayru", out NpcCharacter? nayru) ||
            !_nayruActors.TryGetValue("Ralph", out NpcCharacter? ralph))
        {
            AdvanceNayruPortalActor();
            AdvanceRalphPossessionScript();
            return;
        }

        state.Elapsed++;
        int elapsed = state.Elapsed;

        Vector2 before = nayru.Position;
        _nayruPossessionScript.AdvanceFrame();
        if (before.Y != nayru.Position.Y && state.NayruMoveStart < 0)
            state.NayruMoveStart = elapsed;

        // Native Nayru substate 1 runs the script before its own palette
        // and sway tail. The actual counter2, including its setup visit,
        // gates horizontal sway; there is no second movement timer.
        if (_entities.RuntimeState.ReadWramByte(0xcfd0) == 0x16 && !state.PaletteComplete)
        {
            if (_nayruPossessionScript.Counter2 != 0 && (_entities.FrameCounter & 7) == 0)
            {
                ReadOnlySpan<int> sway = [-1, -1, -1, 0, 1, 1, 1, 0];
                int x = sway[(_entities.FrameCounter >> 3) & 7];
                nayru.Position = OracleObjectPosition.FromPixels(nayru.Position).Add(0, x * 256).PrecisePosition;
                state.SwayX += x;
                state.MinimumSwayX = Math.Min(state.MinimumSwayX, state.SwayX);
                state.MaximumSwayX = Math.Max(state.MaximumSwayX, state.SwayX);
                if (state.MaximumSwayX - state.MinimumSwayX >= 3)
                    Observe("PossessionSway", "Nayru");
            }
            UpdateNayruPossessionPalette(state, nayru);
        }

        Vector2 ralphBefore = ralph.Position;
        AdvanceRalphPossessionScript();
        if (ralphBefore.Y != ralph.Position.Y && state.RalphMoveStart < 0)
            state.RalphMoveStart = elapsed;

        if (_nayruPossessionScript.Active)
            return;

        bool movementSynchronized =
            state.NayruMoveStart == 154 && state.RalphMoveStart == 224 &&
            nayru.Position == new Vector2(0x78, 0x28) &&
            ralph.Position == state.RalphStart + Vector2.Down * 16.0f &&
            _nayruActors.IsUsingAnimation("Nayru", 2) &&
            _nayruActors.IsUsingAnimation("Ralph", 0);
        if (movementSynchronized)
            Observe("PossessionMovementSync", "Nayru");
        _nayruPossessionState = null;
        _nayruPortalMotion.Start();
    }

    private void AdvanceNayruPortalActor()
    {
        if (!_nayruPortalMotion.Active || !_nayruActors.TryGetActive("Nayru", out NpcCharacter nayru)) return;
        if (_nayruPortalMotion.Substate == 8)
        {
            _nayruTravelScript.AdvanceFrame();
            if (_nayruTravelScript.Active && _nayruTravelScript.ObjectByte(0x3d) != 0)
                nayru.SetScriptVisible((_entities.FrameCounter & 1) != 0);
            return;
        }
        if (_nayruPortalMotion.Advance(nayru, _entities.RuntimeState.ReadWramByte(0xcfd0) == 0x1a,
            index => _nayruActors.SetAnimation("Nayru", index), _context.Sound.PlaySound))
        {
            _entities.RuntimeState.SetWramByte(0xcfd0, 0x1b);
            _nayruTravelScript.Start(nayru);
            Observe("PortalFlight", "Nayru", position: nayru.Position);
        }
    }

    private void AdvanceRalphPossessionScript()
    {
        if (!_ralphPossessionScript.Active) return;
        _ralphPossessionScript.AdvanceFrame();
        // ralphSubid00 runs a second animation update after the script
        // whenever counter2 is nonzero and speed >= SPEED_100.
        if (_ralphPossessionScript.Counter2 != 0 && _ralphPossessionScript.Speed >= ObjectSpeed.Speed100 &&
            _nayruActors.TryGetActive("Ralph", out NpcCharacter ralph))
            ralph.AdvanceAnimationUpdates(1);
    }

    private void UpdateNayruPossessionPalette(
        NayruPossessionState state,
        NpcCharacter nayru)
    {
        if (state.PaletteComplete || --state.PaletteCounter != 0)
            return;

        state.PossessedPalette = !state.PossessedPalette;
        SetNayruPossessionPalette(nayru, state.PossessedPalette);

        if ((_entities.FrameCounter & 1) == 0)
        {
            // nayruUpdatePossessionPaletteDurations owns five var38
            // phases. Equal durations advance to the rapid-flicker phase,
            // not directly to fully possessed.
            switch (state.PalettePhase)
            {
                case 0:
                    state.NormalPaletteFrames--;
                    state.PossessedPaletteFrames++;
                    if (state.NormalPaletteFrames == state.PossessedPaletteFrames)
                        state.PalettePhase++;
                    break;
                case 1:
                    state.NormalPaletteFrames--;
                    state.PossessedPaletteFrames--;
                    if (state.PossessedPaletteFrames == 2)
                    {
                        state.PaletteHold = 0x10;
                        state.PalettePhase++;
                    }
                    break;
                case 2:
                    if (--state.PaletteHold == 0) state.PalettePhase++;
                    break;
                case 3:
                    state.NormalPaletteFrames++;
                    state.PossessedPaletteFrames++;
                    if (state.PossessedPaletteFrames == 8) state.PalettePhase++;
                    break;
                case 4:
                    state.NormalPaletteFrames--;
                    state.PossessedPaletteFrames++;
                    if (state.PossessedPaletteFrames == 0x10)
                    {
                        state.PaletteComplete = true;
                        state.PossessedPalette = true;
                        SetNayruPossessionPalette(nayru, possessed: true);
                        // Native substate 2 continues the script but no
                        // longer animates until the later portal jump.
                        nayru.SetAnimationRate(0);
                        return;
                    }
                    break;
                default: throw new InvalidOperationException("Invalid native possession palette phase.");
            }
        }

        state.PaletteCounter = state.PossessedPalette
            ? state.PossessedPaletteFrames
            : state.NormalPaletteFrames;
    }

    private void SetNayruPossessionPalette(NpcCharacter nayru, bool possessed)
    {
        ulong previous = nayru.CurrentAnimationPixelHash;
        nayru.SetScriptPaletteOverride(
            possessed ? _nayruDatabase.PossessedSpritePalette : null);
        if (previous != nayru.CurrentAnimationPixelHash)
            Observe("PossessionBlink", "Nayru", possessed ? 1 : 0);
    }

    private void StartGhostVeranEmergence()
    {
        if (!_nayruActors.TryGetValue("GhostVeran", out NpcCharacter? ghost))
            throw new InvalidOperationException("Nayru phase $17 has no Ghost Veran $3e:$00.");
        // The source Nayru script already published phase $17 and the
        // persistent room flag. Ghost's own next visit installs substate8.
        _ghostScript.Start(ghost);
    }

    private void SpawnHumanVeran()
    {
        // Ghost substate 2 creates the human interaction, then enters
        // substate 3 with var39 incremented and animation zero reinstalled.
        NpcCharacter ghost = _nayruActors["GhostVeran"];
        NpcCharacter human = _nayruActors.Spawn(
            "HumanVeran", "HumanVeran", OracleObjectMath.ToPixelPosition(ghost.Position),
            diagnostics: actor => new(1, OracleObjectPosition.FromPixels(actor.Position), true,
                Counter1: _humanVeranScript.Counter1));
        human.SetScriptAnimation(_nayruDatabase.Actor("HumanVeran").Animation(0));
        // humanVeran.s never calls interactionAnimate; only its own script
        // selects animation frames. Its initial state-zero visit draws $82.
        human.SetAnimationRate(0);
        human.SetScriptVisible(true);
        human.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(0x82));
        _entities.RuntimeState.SetWramByte(0xcfd1, 1);
        _humanVeranScript.Start(human);
        _nayruUpdateVeranFacingTarget = false;
        BeginGhostFormFlicker((int)SoundId.SndTeleport);
    }

    private void BeginGhostFormFlicker(int sound)
    {
        NpcCharacter ghost = _nayruActors["GhostVeran"];
        _nayruActors.SetAnimation("GhostVeran", 0);
        ghost.SetAnimationRate(0);
        _context.Sound.PlaySound(sound);
    }

    private void HideGhostVeranAfterPossession(NpcCharacter ghost)
    {
        // scriptend in substate 6 hides, but retains, the original ghost slot.
        _ghostChargeHidden = true;
        _nayruUpdateVeranFacingTarget = false;
        ghost.SetScriptVisible(false);
        if (ghost.Active && !ghost.Visible)
            Observe("GhostHiddenAfterPossession", "GhostVeran");
    }

    private void SpawnRalphSword()
    {
        if (!_entities.InteractionSlotAvailable) return;
        ActorRecord record = _nayruDatabase.Actor("RalphSword");
        var sword = NpcCharacter.CreateFromRecord(
            record.ToNpcRecord(_rooms.ActiveGroup, _rooms.CurrentRoom.Id), AgesGameContent.AssetRoot);
        sword.Name = "NayruIntro_RalphSword";
        sword.Position = _nayruActors["Ralph"].Position;
        _nayruActors.Register("RalphSword", sword);
        _entities.AddEntity(new LinkedSwordRoomEntity(sword,
            () => _nayruActors.TryGetActive("Ralph", out NpcCharacter ralph) ? ralph : null,
            record.Animation, () => _ralphPossessionScript.ObjectByte(0x3f)));
    }

    private void UpdateNayruRalphSword()
    {
        // The shared linked-sword interaction owns position, animation,
        // native allocation and visibility. This observer is diagnostic only.
        if (!_nayruActors.TryGetActive("RalphSword", out NpcCharacter sword) || !sword.Visible ||
            !_nayruActors.TryGetActive("Ralph", out NpcCharacter ralph))
            return;
        if (sword.CurrentAnimationOpaquePixels > 0)
            Observe("RalphSwordVisible", "RalphSword", ralph.CurrentAnimationParameter & 0x7f, sword.Position);
        if (_nayruActors.TryGetValue("Nayru", out NpcCharacter? nayru) &&
            ralph.Position.DistanceTo(nayru.Position) >= 32.0f)
            Observe("RalphSwordSpacing", "RalphSword");
    }

    private NpcCharacter SpawnCollapsedImpa(Vector2 position, string name)
    {
        ActorRecord actor = _nayruDatabase.Actor("AftermathImpa");
        // subid $01 state 0 explicitly selects animation $06 after loading
        // spr_impafainted; that sheet's first body tiles are OAM slots 0 and 2.
        string animation = actor.Animation(6);
        NpcRecord record = actor.ToNpcRecord(
            _nayruRecord.Group, _nayruRecord.Room) with
        {
            SpriteName = "spr_impafainted",
            TileBase = 0,
            UpAnimation = animation,
            RightAnimation = animation,
            DownAnimation = animation,
            LeftAnimation = animation
        };
        NpcCharacter npc = _entities.Spawn<NpcCharacter>(new CutsceneNpcSpawn(record, name));
        npc.Position = position;
        _nayruActors.Register(name, npc);
        if (record.DownAnimation == actor.Animation(6) &&
            npc.CurrentAnimationOpaquePixels > 0)
        {
            Observe("CollapsedImpaRendered", name, position: position);
        }
        return npc;
    }

    private void ActivateNayruPortal()
    {
        // The preceding PART handler has already published the real signal.
        _rooms.SaveData.SetRoomFlag(
            _nayruRecord.Group, _nayruRecord.Room,
            (byte)_nayruRecord.CompletionRoomFlag);
        Vector2 point = new(
            (_nayruRecord.PortalPosition & 0x0f) * OracleRoomData.MetatileSize + 8,
            (_nayruRecord.PortalPosition >> 4) * OracleRoomData.MetatileSize + 8);
        byte current = _nayruRoom!.GetMetatile(point);
        _nayruRoom.ReplaceMetatile(
            point, current, (byte)_nayruRecord.PortalTile, _animationTick());
        _roomView.QueueRedraw();
    }

    internal void BeginNayruVignette(int index)
    {
        _nayruRoom?.ClearTemporaryBackgroundPalette(_animationTick());
        ClearNayruActors();
        VignetteRecord vignette = _nayruDatabase.Vignette(index);
        LoadNayruCutsceneRoom(vignette.Group, vignette.Room, includeTimePortals: false);
        _nayruVignetteIndex = index;
        _nayruVignetteElapsed = 0;
        _entities.RuntimeState.SetWramByte(0xcfd1, 0);
        _entities.RuntimeState.SetWramByte(0xcfdf, 0);
        Observe("VignetteVisited", value: 1 << index);
        _player.ClearNativeItemParents();
        _player.ClearLinkObjectForCutscene();
        // loadGfxRegisterStateIndex $02 restores the status bar after each
        // cutscene_loadRoomObjectSetAndFadein room load.
        _nayruHud.Visible = true;
        switch (index)
        {
            case 0:
                foreach (var instruction in _nayruDatabase.LightningVignettePlacements)
                {
                    IRoomEntity entity = instruction.Id switch
                    {
                        0x3a => _nayruActors.CreateVignettePlacement(instruction, "VignetteGuy",
                            InitializeLightningVillager, actor => UpdateLightningVillager(actor, _vignetteGuyState, false),
                            actor => CaptureLightningVillager(actor, _vignetteGuyState, false)),
                        0x44 => _nayruActors.CreateVignettePlacement(instruction, "VignetteOldMan",
                            InitializeVignetteOldMan, UpdateVignetteOldMan,
                            actor => new(1, OracleObjectPosition.FromPixels(actor.Position), true,
                                _vignetteOldManScript.ZFixed, _vignetteOldManScript.Counter1, 0),
                            hidden: true, initialAnimationUpdates: 1),
                        0x3b => _nayruActors.CreateVignettePlacement(instruction, "VignetteGirl",
                            InitializeLightningVillager, actor => UpdateLightningVillager(actor, _vignetteGirlState, true),
                            actor => CaptureLightningVillager(actor, _vignetteGirlState, true)),
                        0x6b => new NayruLightningVignetteController(_context, instruction, _nayruDatabase, SpawnNayruLightning),
                        _ => throw new InvalidOperationException($"Unexpected source lightning vignette object {instruction.Source}.")
                    };
                    _entities.AddEntity(entity);
                }
                break;
            case 1:
                foreach (VignetteMonkeyRecord record in
                    _nayruDatabase.VignetteMonkeys.OrderBy(record => record.Index == 0 ? -1 : 10 - record.Index))
                {
                    NpcCharacter monkey = _nayruActors.Spawn(
                        "Monkey", $"VignetteMonkey{record.Index}",
                        new Vector2(record.X, record.Y));
                    monkey.SetScriptAnimation(
                        _nayruDatabase.Actor("Monkey").Animation(record.Animation));
                    // the parent occupies the first slot, then creates var03
                    // $09 through $01. Each initializer consumes two RNG values.
                    int random = _entities.NextRandomValue() & 0x0f;
                    int startupDelay = random == 0 ? 0x100 : random;
                    monkey.AdjustInitialAnimationCounter(random - 7);
                    int[] jumpSpeeds = [-0x80, -0xa0, -0x70, -0x90];
                    int jumpSpeed = jumpSpeeds[
                        _entities.NextRandomValue() & 3];
                    NayruVignetteMonkeyState state = new NayruVignetteMonkeyState(
                        monkey, record, startupDelay, jumpSpeed);
                    _nayruVignetteMonkeys.Add(state);
                    if (record.Index is 5 or 8 or 9)
                        monkey.SetAnimationRate(0.0f);
                    if (record.Index == 5)
                        monkey.SetScriptPaletteOverride(_nayruDatabase.BoySpritePalette);
                }
                break;
            case 2:
                NpcCharacter boy = _nayruActors.Spawn("VignetteBoy", "VignetteBoy");
                boy.SetScriptAnimation(_nayruDatabase.Actor("VignetteBoy").Animation(1));
                boy.SetScriptPaletteOverride(_nayruDatabase.BoySpritePalette);
                boy.SetAnimationRate(0.0f);
                NpcCharacter lady = _nayruActors.Spawn("VignetteLady", "VignetteLady");
                lady.SetScriptAnimation(_nayruDatabase.Actor("VignetteLady").Animation(0));
                _stoneChildVignette = new NayruStoneChildVignette(
                    _context, _nayruActors, _nayruDatabase, SpawnNayruExclamation);
                break;
        }
        // cutscene_loadRoomObjectSetAndFadein calls refreshObjectGfx
        // after parsing the new source object stream, before object visits.
        _entities.RefreshRoomObjectGraphicsOwners();
    }

    internal void BeginNayruAftermath()
    {
        ClearNayruActors();
        LoadNayruCutsceneRoom(
            _nayruRecord.Group, _nayruRecord.Room, includeTimePortals: true);
        // nayruSingingStateF installs PALH_99 again after loading room 0:39.
        // Signal $1e later starts the transition back to paletteData4a30.
        _nayruRoom!.SetTemporaryBackgroundPalette(_nayruDatabase.DarkBackgroundPalettes, 1.0f);
        _player.Visible = true;
        _nayruHud.Visible = true;
        NpcCharacter ralph = _nayruActors.Spawn("AftermathRalph", "AftermathRalph");
        // @initSubid02 selects animation $09 before ralphSubid02Script starts.
        ralph.SetScriptAnimation(_nayruDatabase.Actor("AftermathRalph").Animation(9));
        SpawnCollapsedImpa(new Vector2(0x38, 0x68), "AftermathImpaCollapsed");
        _entities.RefreshRoomObjectGraphicsOwners();
        // state $0f issues these back-to-back after restoring room 0:39.
        _context.Sound.PlaySound(SoundId.SndCtrlMediumFadeOut);
        _context.Sound.PlaySound(SoundId.MusSadness);
        _player.RequestNativeLinkInitialization();
        _player.SetNativeCutsceneCoordinates(0x38, 0x58);
        SetLinkCutsceneFacing(Vector2I.Up);
        _nayruTrackAftermathRalphFacing = true;
    }

    private void FinishAftermathRalphDeparture()
    {
        _nayruTrackAftermathRalphFacing = false;
        _nayruActors.Hide("AftermathRalph");
        _impaRecoveryElapsed = 0;
    }

    private void LoadNayruCutsceneRoom(int group, int room, bool includeTimePortals)
    {
        OracleRoomData loaded = _rooms.LoadCutsceneRoom(group, room);
        // LoadCutsceneRoom intentionally bypasses the ordinary entity-loaded
        // notification. Reapply the completed $0:$39 portal explicitly when
        // the vignette sequence returns to the source room, just as the
        // ordinary entry path does.
        RestoreCompletedPortal(group, loaded);
        _nayruRoom = loaded;
        _roomView.SetRoom(loaded);
        _entities.LoadCutsceneRoom(group, loaded, includeTimePortals);
        _transitions.ResetCamera();
    }

    private void RestoreAftermathImpa()
    {
        Vector2 position = _nayruActors["AftermathImpaCollapsed"].Position;
        _nayruActors.Hide("AftermathImpaCollapsed");
        NpcCharacter impa = _nayruActors.Spawn(
            "AftermathImpa", "AftermathImpa", position);
        impa.SetScriptAnimation(_nayruDatabase.Actor("AftermathImpa").Animation(2));
        _impaRecoveryElapsed = -1;
    }

    private void BeginNayruSwordGift()
    {
        RemoveNayruSwordEffect();
        TreasureObjectRecord sword =
            InitialImpaGift;
        _nayruSwordEffect = new ChestTreasureEffect { Name = "NayruSwordGift", ZIndex = ObjectDrawPriority.FixedHighPriorityZIndex };
        _nayruSwordEffect.Initialize(
            // treasure grab mode $01 calls objectTakePositionWithOffset with
            // b=$f2/c=$fc: 14 pixels above and four pixels left of Link.
            _player.Position + new Vector2(-4, -14),
            _treasures.GetObjectVisual(sword.Graphic));
        _roomView.GetParent().AddChild(_nayruSwordEffect);
    }

    private void GrantNayruSword()
    {
        _inventory.GiveTreasure(InitialImpaGift);
        _player.BeginGetItemOneHandPose();
        // TREASURE_OBJECT_SWORD_00 uses grab mode $01; treasure state 3 plays
        // its collection behavior's SND_GETITEM as Link raises the item.
        _context.Sound.PlaySound(SoundId.SndGetItem);
        _nayruHud.Refresh();
        Observe(_rooms.SaveData.IsLinkedGame ? "ShieldGift" : "SwordGift", "Player");
    }

    private TreasureObjectRecord InitialImpaGift => _treasures.GetObject(
        _rooms.SaveData.IsLinkedGame ? "TREASURE_OBJECT_SHIELD_00" : "TREASURE_OBJECT_SWORD_00");

    private void FinishNayruIntro()
    {
        if (_nayruStage == NayruStage.None)
            return;
        _rooms.SaveData.SetGlobalFlag(_nayruRecord.IntroFlag);
        _nayruRoom?.ClearTemporaryBackgroundPalette(_animationTick());
        ClearNayruActors();
        RemoveNayruSwordEffect();
        _nayruFade.Color = new Color(1, 1, 1, 0);
        RestoreFadeAfterSinging();
        _nayruHud.Visible = true;
        _player.Visible = true;
        _linkMotion.Clear();
        _player.EndCutsceneControl(this);
        _player.Face(Vector2I.Left);
        _nayruTrackLinkVeranFacing = false;
        _nayruTrackRalphVeranFacing = false;
        _nayruUpdateVeranFacingTarget = false;
        _nayruTrackAftermathRalphFacing = false;
        _commandRunner.Clear();
        _linkCutsceneInitializationPending = _linkGreetingSignalPending = _linkRevealSignalPending = false;
        _linkRoomRestorePending = _roomRestoreFromSinging = _nayruPossessionAnimationPending = false;
        _linkGreetingCounter = -1;
        _nayruStage = NayruStage.None;
        _ghostScript.Clear();
        _humanVeranScript.Clear();
        _ghostChargeTail.Clear();
        _nayruPossessionScript.Clear();
        _ralphPossessionScript.Clear();
        _nayruTravelScript.Clear();
        _vignetteOldManScript.Clear();
        _vignetteGirlScript.Clear();
        _vignetteGuyState.Clear();
        _vignetteGirlState.Clear();
        _nayruPortalMotion.Clear();
        _ghostChargeHidden = _ghostEmergencePending = false;
        _bearRunner.Clear();
        _bearTalked = false;
        ResetBirdConversation();
        _ghostRiseCounter = -1;
    }

    private void ClearNayruActors()
    {
        _ralphPossessionScript.Clear();
        _nayruTravelScript.Clear();
        _vignetteOldManScript.Clear();
        _vignetteGirlScript.Clear();
        _vignetteGuyState.Clear();
        _vignetteGirlState.Clear();
        _nayruPortalMotion.Clear();
        _nayruActors.Clear(deactivateActors: true);
        _nayruFleeingAudience.Clear();
        ClearAudienceScripts();
        _nayruVignetteMonkeys.Clear();
        _nayruVignetteIndex = -1;
        _vignetteLoadedThisUpdate = false;
        ClearNayruEffects(deactivateActors: true);
        _stoneChildVignette = null;
        _aftermathPaletteElapsed = -1;
        _impaCollapsePending = false;
        _impa = null;
    }

    private void ClearNayruEffects(bool deactivateActors)
    {
        if (deactivateActors)
        {
            foreach (TimedNayruEffect effect in _nayruEffects)
                if (GodotObject.IsInstanceValid(effect.Actor)) effect.Actor.SetActive(false);
        }
        _nayruEffects.Clear();
        if (deactivateActors)
            foreach (var lightning in _nayruLightning)
                if (!lightning.Finished) _entities.RetireEntity(lightning);
        _nayruLightning.Clear();
        if (deactivateActors)
            foreach (var (note, _, _) in _singingNotes)
                _entities.RetireEntity(note);
        _singingNotes.Clear();
    }

    private void RemoveNayruSwordEffect()
    {
        _player.EndGetItemOneHandPose();
        if (_nayruSwordEffect is null)
            return;
        Node? parent = _nayruSwordEffect.GetParent();
        parent?.RemoveChild(_nayruSwordEffect);
        _nayruSwordEffect.QueueFree();
        _nayruSwordEffect = null;
    }

    public void Cancel() => Cancel(deactivateActors: true);

    internal void Cancel(bool deactivateActors)
    {
        if (_portalController is PortalControllerState.VignetteFadeOut or PortalControllerState.VignetteFadeIn or PortalControllerState.AftermathFadeIn)
            _transitions.CancelNativeWhiteFade(clearPresentation: true);
        _portalController = PortalControllerState.Inactive;
        if (_player.IsCutsceneControlOwner(this) && !_player.NativeObjectSlotAllocated)
            _player.RequestNativeLinkInitialization();
        _linkMotion.Clear();
        if (_nayruStage == NayruStage.BearLead && _player.IsCutsceneControlOwner(this) &&
            _entities.RuntimeState.ReadWramByte(AgesWramAddress.wDisabledObjects) == 0x11)
            _entities.RuntimeState.SetWramByte(AgesWramAddress.wDisabledObjects, 0);
        _nayruSingingScreen?.QueueFree();
        _nayruSingingScreen = null;
        _nayruReturningRoom = false;
        RestoreFadeAfterSinging();
        _nayruFade?.Set("color", new Color(1, 1, 1, 0));
        if (_nayruHud is not null)
            _nayruHud.Visible = true;
        _player.Visible = true;
        _nayruRoom?.ClearTemporaryBackgroundPalette(_animationTick());
        _nayruActors.Clear(deactivateActors);
        _nayruFleeingAudience.Clear();
        ClearAudienceScripts();
        _nayruVignetteMonkeys.Clear();
        _nayruVignetteIndex = -1;
        _vignetteLoadedThisUpdate = false;
        ClearNayruEffects(deactivateActors);
        _stoneChildVignette = null;
        _aftermathPaletteElapsed = -1;
        _impaCollapsePending = false;
        RemoveNayruSwordEffect();
        _commandRunner.Clear();
        _ghostScript.Clear();
        _humanVeranScript.Clear();
        _ghostChargeTail.Clear();
        _nayruPossessionScript.Clear();
        _ralphPossessionScript.Clear();
        _nayruTravelScript.Clear();
        _vignetteOldManScript.Clear();
        _vignetteGirlScript.Clear();
        _vignetteGuyState.Clear();
        _vignetteGirlState.Clear();
        _nayruPortalMotion.Clear();
        _ghostChargeHidden = _ghostEmergencePending = false;
        _bearRunner.Clear();
        _bearTalked = false;
        ResetBirdConversation();
        _ghostRiseCounter = -1;
        _nayruTrackLinkVeranFacing = false;
        _nayruTrackRalphVeranFacing = false;
        _nayruUpdateVeranFacingTarget = false;
        _nayruTrackAftermathRalphFacing = false;
        _nayruGhostRumbling = false;
        _impaRecoveryElapsed = -1;
        _nayruRoom = null;
        _linkCutsceneInitializationPending = _linkGreetingSignalPending = _linkRevealSignalPending = false;
        _linkRoomRestorePending = _roomRestoreFromSinging = _nayruPossessionAnimationPending = false;
        _linkGreetingCounter = -1;
        _nayruStage = NayruStage.None;
        _player.EndCutsceneControl(this);
    }

    private void ShowNayruText(int textId)
    {
        if (_rooms.SaveData.IsLinkedGame)
            textId = textId switch { 0x0112 => 0x0113, 0x0115 => 0x0116, 0x001c => 0x001f, _ => textId };
        TextRecord text = _nayruDatabase.Text(textId);
        // The importer separates initial $0c:$20-$23 commands from text.
        // Restore the command for the shared textbox parser: $00 is fixed
        // top, not its otherwise automatic placement argument.
        string message = text.TextboxPosition >= 0
            ? $"\\pos({text.TextboxPosition}){text.Message}"
            : text.Message;
        _context.ShowDialogue(message, sourceTextId: textId);
    }

    private void Observe(
        string observation,
        string? actor = null,
        int value = 0,
        Vector2 position = default) =>
        _context.CommandTraceSink?.RecordObservation(
            new CutsceneObservationTraceEntry(
                _entities.FrameCounter,
                "NayruIntro",
                observation,
                actor is null
                    ? (CutsceneActorId?)null
                    : new CutsceneActorId(actor),
                value,
                position));

    public override RoomEventContext Context => _context;
    public override int ReadMemory(string binding) => binding switch
    {
        "wram:cfd0" or "NayruPossessionPhase" or "NayruScenePhase" => _entities.RuntimeState.ReadWramByte(0xcfd0),
        "NayruPortalSignal" => _entities.RuntimeState.ReadWramByte(0xcfd2),
        "NayruVignetteSignal" => _entities.RuntimeState.ReadWramByte(0xcfd1),
        _ => base.ReadMemory(binding)
    };


    public override void WriteMemory(string binding, int value)
    {
        switch (binding)
        {
            case "NayruVignetteComplete":
                _entities.RuntimeState.SetWramByte(0xcfdf, (byte)value);
                break;
            case "NayruHumanFormSignal":
                _entities.RuntimeState.SetWramByte(0xcfd1, (byte)value);
                break;
            case "NayruScenePhase":
            case "NayruPossessionPhase":
                _entities.RuntimeState.SetWramByte(0xcfd0, (byte)value);
                if (value == 0x17) _ghostEmergencePending = true;
                break;
            case "NayruExtraGfxOwner":
                _entities.RuntimeState.SetWramByte(AgesWramAddress.wInteractionIDToLoadExtraGfx, (byte)value);
                break;
            case "NayruExtraGfxIndex":
                _entities.RuntimeState.SetWramByte(AgesWramAddress.wLoadedTreeGfxIndex, (byte)value);
                break;
            case "NayruGhostChargeSignal":
                _entities.RuntimeState.SetWramByte(0xcfd0, (byte)value);
                _nayruGhostRumbling = false;
                break;
            default: throw UnsupportedCommand($"write '{binding}'");
        }
    }

    public override void SetDisabledObjects(int value)
    {
        if (value is not (0 or 0x11))
            throw UnsupportedCommand($"set disabled objects wDisabledObjects=${value:x2}");
        _entities.RuntimeState.SetWramByte(AgesWramAddress.wDisabledObjects, (byte)value);
        if (value == 0) _player.EndCutsceneControl(this);
        else _player.BeginCutsceneControl(owner: this);
    }

    public override void InitializeActorCollisionRadii(string actor) =>
        _audienceScripts[actor].Binding.Require(actor).InitializeCollisionRadii();

    public override bool TryRegisterActorButton(string actor, bool replace) =>
        _audienceScripts[actor].Binding.TryRegisterButton(actor, replace);

    public override bool TryConsumeActorButton(CutsceneActorId actor)
    {
        switch (actor.Value)
        {
            case "Bear":
                bool bear = _bearTalked;
                _bearTalked = false;
                return bear;
            case "Bird":
                bool bird = _birdTalked;
                _birdTalked = false;
                return bird;
            default:
                if (_audienceScripts.TryGetValue(actor.Value, out var audience)) return audience.Binding.ConsumeButton(_player);
                throw UnsupportedCommand($"consume {actor}'s A button");
        }
    }

    public override void MoveActorAtSpeed(string actor, int speed, int angle)
    {
        if (actor == "Bear")
        {
            _bearObjectPosition = NativeObjectMovement.ApplySpeed(
                _entities.RuntimeState, _bearObjectPosition, speed, angle);
            _nayruActors[actor].Position = _bearObjectPosition.PixelPosition;
            return;
        }
        var position = NativeObjectMovement.ApplySpeed(
            _entities.RuntimeState, OracleObjectPosition.FromPixels(ActorPosition(actor)), speed, angle);
        SetActorPosition(actor, position.PrecisePosition, Vector2.Zero, Vector2.Zero);
    }

    public override void SetActorCoordinates(string actor, int y, int x)
    {
        var old = OracleObjectPosition.FromPixels(ActorPosition(actor));
        var position = new OracleObjectPosition(
            (ushort)((y << 8) | (old.YFixed & 0xff)),
            (ushort)((x << 8) | (old.XFixed & 0xff)));
        SetActorPosition(actor, position.PrecisePosition, Vector2.Zero, Vector2.Zero);
    }

    public override void WriteObjectByte(string actor, int address, int value)
    {
        // Ralph's retained var3f is owned by the script runner; the
        // following source memory writes publish the graphics request.
        if (actor == "Ralph" && address == 0x3f && value == 0xff) return;
        if (actor == "Nayru" && address == 0x3d && value == 1) return;
        if (actor == "Nayru" && address == 0x1c && value == 6)
        {
            SetNayruPossessionPalette(_nayruActors[actor], possessed: true);
            return;
        }
        throw UnsupportedCommand($"write actor {actor} field 0x{address:x2} = 0x{value:x2}");
    }
    bool ICutsceneCommandHost.HasActorBinding(CutsceneActorId actor) =>
        actor.Value is "Player" or "Impa" or "GhostVeran" or "HumanVeran" or
            "RalphSword" or "AftermathRalph" or "AftermathImpa" ||
        _nayruDatabase.HasActor(actor.Value);

    void ICutsceneCommandHost.ShowText(int textId, string message) =>
        ShowNayruText(textId);

    void ICutsceneCommandHost.SetActorAnimation(
        string actor,
        int animation,
        string encodedAnimation)
    {
        _nayruActors.SetAnimation(actor, animation);
        if (actor == "Ralph" && animation == 3 && _entities.RuntimeState.ReadWramByte(0xcfd2) != 0 &&
            _entities.RuntimeState.ReadWramByte(0xd030) == 3)
            Observe("GhostTrackingPhase", "Ralph", 0x20);
    }

    void ICutsceneCommandHost.SetActorMovementAnimation(
        string actor,
        int angle,
        string encodedAnimation) =>
        _nayruActors.SetAnimation(actor, AnimationForFacing(
            FacingForDelta(OracleObjectMovement.Shared.Direction(angle))));

    void ICutsceneCommandHost.SetActorZ(string actor, int zFixed) =>
        _nayruActors[actor].SetScriptDrawOffset(new Vector2(0, zFixed / 256.0f));

    void ICutsceneCommandHost.SetActorVisible(string actor, bool visible) =>
        _nayruActors[actor].SetScriptVisible(visible);

    Vector2 ICutsceneCommandHost.GetActorPosition(CutsceneActorId actor) =>
        ActorPosition(actor.Value);

    void ICutsceneCommandHost.SetActorPosition(
        CutsceneActorId actor,
        Vector2 position,
        Vector2 facingDelta,
        Vector2 movement) =>
        SetActorPosition(actor.Value, position, facingDelta, movement);

    void ICutsceneCommandHost.CompleteActorTranslation(CutsceneActorId actor)
    {
        if (actor.Value == "Player")
        {
            // linkCutscene3 stops calling specialObjectAnimate when each
            // counter reaches zero. Clear Player's walking-body selection on
            // that same fixed update while preserving the final facing.
            _player.AdvanceCutsceneMovement(Vector2.Zero, Vector2I.Zero);
        }
    }

    void ICutsceneCommandHost.DeleteActor(CutsceneActorId actor) =>
        _nayruActors.Hide(actor.Value);

    void ICutsceneCommandHost.OrRoomFlag(int flag) =>
        _rooms.SaveData.SetRoomFlag(
            _nayruRecord.Group, _nayruRecord.Room, (byte)flag);

    void ICutsceneCommandHost.RunNativeHandler(string handler)
    {
        if (handler.StartsWith("AudienceMask:", StringComparison.Ordinal))
        {
            string[] fields = handler.Split(':');
            MarkAudience(fields[1], Convert.ToInt32(fields[2], 16));
            return;
        }
        if (handler.StartsWith("AudienceFaceLink:", StringComparison.Ordinal))
        {
            string actor = handler["AudienceFaceLink:".Length..];
            Vector2I facing = RoomEventResources.DirectionToward(
                _nayruActors[actor].Position, _player.Position);
            _nayruActors.SetAnimation(actor, AnimationForFacing(facing));
            return;
        }
        if (handler.StartsWith("BeginGhostCharge:", StringComparison.Ordinal))
        {
            BeginGhostCharge(Convert.ToInt32(handler["BeginGhostCharge:".Length..], 16));
            return;
        }
        if (handler.StartsWith("BeginGhostReturnFlicker:", StringComparison.Ordinal))
        {
            // ghost substate 4 observes cfd1=$02 and freezes animation
            // on this visit, preceding the first flicker update.
            BeginGhostFormFlicker(Convert.ToInt32(handler["BeginGhostReturnFlicker:".Length..], 16));
            return;
        }
        if (handler.StartsWith("StorySignal:", StringComparison.Ordinal))
        {
            var fields = handler.Split(':');
            _entities.RuntimeState.SetWramByte(Convert.ToInt32(fields[1], 16), Convert.ToByte(fields[2], 16));
            return;
        }
        if (handler.StartsWith("SetLinkAnimation:", StringComparison.Ordinal))
        {
            _player.SetNativeCutsceneAnimation(Convert.ToInt32(handler["SetLinkAnimation:".Length..], 16));
            return;
        }
        switch (handler)
        {
            case "AudienceCompareLinkX":
                _monkeyTalkDirection = _player.Position.X > _nayruActors["Monkey"].Position.X ? 1 : 0;
                break;
            case "AudienceApplyMonkeyFacing":
                _nayruActors.SetAnimation("Monkey", _monkeyTalkDirection);
                break;
            case "BirdAlwaysUpdate": _birdAlwaysUpdates = true; break;
            case "BirdStartHop": _birdHopping = true; break;
            case "BirdCompareLinkX":
                _birdTalkDirection = _player.Position.X > _nayruActors["Bird"].Position.X ? 1 : 0;
                break;
            case "BirdOffsetTalkDirection": _birdTalkDirection += 2; break;
            case "BirdApplyTalkDirection": _nayruActors.SetAnimation("Bird", _birdTalkDirection); break;
            case "BirdMarkAudience":
                MarkAudience("Bird", 1);
                break;
            case "BirdStopHop": _birdHopping = false; break;
            case "BirdGround":
                // the source clears zh, not the low fractional position byte.
                _birdTalkZ &= 0xff;
                _nayruActors["Bird"].SetScriptDrawOffset(Vector2.Zero);
                break;
            case "BirdStopAlwaysUpdate": _birdAlwaysUpdates = false; break;
            case "SetupNayruPossessionScene": SetupNayruPossessionScene(); break;
            case "BeginNayruRoomReturnFade":
                // reloadGraphicsOnExitMenu fades the presentation while the
                // actors are already running under signal $09.
                _nayruRoomReturnFade.Begin(Direction.FromWhite, initialFadeOffset: 0x1e);
                _nayruReturningRoom = !_nayruRoomReturnFade.AdvanceOneUpdate();
                break;
            case "SignalNayruGreeting":
                _entities.RuntimeState.SetWramByte(0xcfd0, 0x0a);
                _linkGreetingSignalPending = true;
                break;
            case "SignalImpaReveal":
                _entities.RuntimeState.SetWramByte(0xcfd0, 0x0e);
                _linkRevealSignalPending = true;
                break;
            case "FacePlayerLeft": SetLinkCutsceneFacing(Vector2I.Left); break;
            case "FastMusicFadeOut":
                _context.Sound.PlaySound(SoundId.SndCtrlFastFadeOut);
                break;
            case "PlaySideviewMusic":
                _context.Sound.PlaySound(SoundId.MusLadxSideview);
                break;
            case "AlarmNayruAudience": AlarmNayruAudience(); break;
            case "SpawnGhostVeran": SpawnGhostVeran(); break;
            case "BeginNayruAudienceEscape": BeginNayruAudienceEscape(); break;
            case "SpawnHumanVeran": SpawnHumanVeran(); break;
            case "ResumeGhostScript":
                // substate 6 resumes the actual ghost script and publishes
                // its high-coordinate cache; the human's own script ends later.
                _nayruVeranFacingTarget = OracleObjectMath.ToPixelPosition(_nayruActors["GhostVeran"].Position);
                _nayruUpdateVeranFacingTarget = true;
                break;
            case "BeginGhostRumble": BeginGhostRumble(); break;
            case "FinishGhostCharge": FinishGhostCharge(); break;
            case "SpawnRalphSword": SpawnRalphSword(); break;
            case "RevealVignetteOldMan":
                _nayruActors["VignetteOldMan"].SetFixedDrawPriority(ObjectDrawPriority.BehindLinkZIndex);
                _nayruActors["VignetteOldMan"].SetScriptVisible(true);
                break;
            case "RestoreAftermathPalette": _aftermathPaletteElapsed = 0; break;
            case "FinishAftermathRalphDeparture": FinishAftermathRalphDeparture(); break;
            case "RestoreAftermathImpa": RestoreAftermathImpa(); break;
            case "BeginNayruSwordGift": BeginNayruSwordGift(); break;
            case "GrantNayruSword": GrantNayruSword(); break;
            case "RemoveNayruSwordEffect": RemoveNayruSwordEffect(); break;
            case "RestoreRoomMusic":
                _context.Sound.PlayRoomMusic(_nayruRecord.Group, _nayruRecord.Room);
                break;
            case "PlaySwordObtained":
                _context.Sound.PlaySound(SoundId.SndSwordObtained);
                break;
            default:
                throw new InvalidOperationException(
                    $"Unknown native Nayru cutscene handler '{handler}'.");
        }
    }

    bool ICutsceneCommandHost.UpdateNativeHandler(
        string handler,
        CutsceneActorId? actor,
        int commandUpdate,
        int frames,
        string payload) => handler switch
        {
            "Jump" => UpdateNayruJump(actor, commandUpdate),
            "GhostInitialRise" => UpdateGhostInitialRise(frames, payload),
            "ObjectMovement" => UpdateObjectMovement(actor, commandUpdate, frames, payload),
            "ParallelObjectMovement" => UpdateParallelObjectMovement(commandUpdate, frames, payload),
            "GhostFlight" => UpdateGhostFlight(actor, commandUpdate, frames, payload),
            "VeranReaction" => UpdateVeranReaction(commandUpdate, frames),
            "LinkAftermathMotion" => _linkMotion.AftermathFinished,
            "WaitForGhostAppearance" => _nayruGhostRevealFlickerRemaining == 0,
            "WaitForHumanVeranSignal" => _entities.RuntimeState.ReadWramByte(0xcfd1) == 2,
            "WaitForPortalActivation" => _portalController == PortalControllerState.Open,
            "WaitForFirstVignette" => _portalController == PortalControllerState.VignetteReady,
            "PossessionWhiteHold" => UpdatePossessionWhiteHold(commandUpdate, frames),
            "WaitForPossessionRecovery" => _nayruPossessionState is null,
            "WaitForImpaRecovery" => _impaRecoveryElapsed >= 182,
            "WaitForVignettesComplete" => _portalController == PortalControllerState.AftermathReady,
            "RoomPalette" => UpdateNayruRoomPalette(commandUpdate, frames),
            "Fade" => UpdateNayruFade(commandUpdate, frames, payload),
            "Flicker" => UpdateNayruFlicker(actor, commandUpdate, frames, payload),
            _ => throw new InvalidOperationException(
                $"Unknown blocking Nayru cutscene handler '{handler}'.")
        };

    private bool UpdatePossessionWhiteHold(int update, int frames)
    {
        if (update + 1 < frames) return false;
        BeginNayruPossessionRecovery();
        return true;
    }

    private bool UpdateGhostFlight(CutsceneActorId? actor, int update, int frames, string payload)
    {
        // writeobjectbyte var38 yields before asm15 / wait 1. The copied
        // lane's in-buffer scriptjump then yields between helper calls.
        if ((update & 1) != 0)
            UpdateObjectMovement(actor, update / 2, (frames - 1) / 2, payload);
        return update + 1 >= frames;
    }

    private bool UpdateVeranReaction(int update, int frames)
    {
        // Link observes $11 before Ralph's script slot. Ralph then yields
        // through checkmemoryeq, setspeed, playsound and movedown. Link's
        // native counter $16 moves 21 times, waits 6, then counter $08 moves
        // seven times. The ghost's concurrent wait 120/setspeed/setangle
        // determines this block's end, independently of both retreats.
        if (update is 1 or 25)
            _context.Sound.PlaySound(SoundId.SndUnknown5);
        if (update is >= 2 and <= 24)
        {
            UpdateObjectMovement(new CutsceneActorId("Ralph"), update - 2, 23, $"{ObjectSpeed.Speed180},16,2,1,1,1");
            // ralphSubid00's tail calls Animate again while counter2 is
            // nonzero and speed >= SPEED_100, including the setup visit.
            if (update < 24)
                _nayruActors["Ralph"].AdvanceAnimationUpdates(1);
        }
        if (update == 26)
            _nayruTrackRalphVeranFacing = true;
        if (update == 36)
            _nayruTrackLinkVeranFacing = true;
        return update + 1 >= frames && _linkMotion.ReactionFinished;
    }

    private bool UpdateParallelObjectMovement(int update, int frames, string payload)
    {
        string[] motions = payload.Split('|');
        if (motions.Length != 2)
            throw new InvalidOperationException($"Invalid initial Nayru parallel movement '{payload}'.");
        foreach (string motion in motions)
        {
            string[] fields = motion.Split(';');
            if (fields.Length != 3 || !int.TryParse(fields[1], out int duration))
                throw new InvalidOperationException($"Invalid initial Nayru parallel motion '{motion}'.");
            if (update < duration)
                UpdateObjectMovement(new CutsceneActorId(fields[0]), update, duration, fields[2]);
        }
        // Ghost counter2 reaches zero one visit before Nayru's. On her
        // terminal visit the ghost runs the following collision sound.
        if (update + 1 >= frames)
            _context.Sound.PlaySound(SoundId.SndKillEnemy);
        return update + 1 >= frames;
    }

    private bool UpdateObjectMovement(
        CutsceneActorId? actorId, int update, int frames, string payload)
    {
        string actor = RequireNativeActor(actorId, "ObjectMovement");
        if (actor == "Player")
            throw UnsupportedCommand("move Link through an interaction instead of his native owner");
        string[] fields = payload.Split(',');
        if (fields.Length != 6 || !int.TryParse(fields[0], out int speed) ||
            !int.TryParse(fields[1], out int angle) || !int.TryParse(fields[2], out int animation) ||
            !int.TryParse(fields[3], out int applications) || !int.TryParse(fields[4], out int skipFinal) ||
            !int.TryParse(fields[5], out int initialDelay) || initialDelay is < 0 or > 4 ||
            applications is < 1 or > 2 || skipFinal is < 0 or > 1)
            throw new InvalidOperationException($"Invalid initial Nayru ObjectMovement '{payload}'.");
        // Directional move selects its animation on the counter-installing
        // visit, after any earlier native setup command has yielded.
        if (update == Math.Max(0, initialDelay - 1))
        {
            if (animation >= 0)
                _nayruActors.SetAnimation(actor, animation);
            // Impa's native script helper animates before the script, so
            // the installed counter affects the following handler visit.
            if (actor == "Impa")
                _nayruActors[actor].SetAnimationRate(NpcCharacter.NativeAnimationUpdatesBySpeed(frames, speed));
        }
        if (update < initialDelay)
            return false;
        bool finished = update + 1 >= frames;
        if (!finished || skipFinal == 0)
        {
            Vector2 before = ActorPosition(actor);
            OracleObjectPosition position = OracleObjectPosition.FromPixels(before);
            for (int index = 0; index < applications; index++)
                position = NativeObjectMovement.ApplySpeed(_entities.RuntimeState, position, speed, angle);
            Vector2 delta = OracleObjectMovement.Shared.Delta(speed, angle) * applications;
            SetActorPosition(actor, position.PrecisePosition, delta, delta);
            Observe("ActorPosition", actor, position: ActorPosition(actor));
        }
        if (finished)
        {
            if (actor == "Impa") _nayruActors[actor].SetAnimationRate(1);
            ((ICutsceneCommandHost)this).CompleteActorTranslation(new CutsceneActorId(actor));
        }
        return finished;
    }

    private void UpdateNativeGhostAppearance()
    {
        if (!_nayruActors.TryGetActive("GhostVeran", out NpcCharacter ghost))
            return;
        // $3e:$00 is always-update. This native counter runs before the
        // separately text-gated script, including throughout active dialogue.
        if (_nayruGhostRevealFlickerRemaining > 0)
        {
            ghost.SetScriptVisible(true);
            if (--_nayruGhostRevealFlickerRemaining != 0)
            {
                ghost.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(
                    (_entities.FrameCounter & 1) != 0 ? 0x80 : 0x83));
                return;
            }
            ghost.SetFixedDrawPriority(ObjectDrawPriority.FixedHighPriorityZIndex);
            _ghostRisePosition = OracleObjectPosition.FromPixels(ghost.Position);
            _ghostRiseCounter = _ghostRiseCommand.Frames;
            _context.Sound.PlaySound(SoundId.MusRoomOfRites);
            return;
        }
        if (_ghostRiseCounter <= 0 || --_ghostRiseCounter == 0)
            return;
        _ghostRisePosition = NativeObjectMovement.ApplySpeed(
            _entities.RuntimeState, _ghostRisePosition,
            _ghostRiseSpeed, ObjectAngle.Up);
        ghost.Position = _ghostRisePosition.PrecisePosition;
    }

    private bool UpdateGhostInitialRise(int frames, string payload)
    {
        if (frames != _ghostRiseCommand.Frames || payload != _ghostRiseCommand.Payload || _ghostRiseCounter < 0)
            throw UnsupportedCommand("wait for an uninitialized or unsupported native Ghost rise");
        return _ghostRiseCounter == 0;
    }

    private bool UpdateNayruJump(CutsceneActorId? actorId, int commandUpdate)
    {
        string actor = RequireNativeActor(actorId, "Jump");
        if (commandUpdate == 0)
        {
            _nativeZFixed = 0;
            _nativeSpeedZ = _nayruRecord.NpcJumpSpeedZ;
            // callscript yields before the jump helper starts on the next update.
            return false;
        }
        if (commandUpdate == 1)
        {
            Observe("RalphJump", actor);
            _context.Sound.PlaySound(SoundId.SndJump);
        }
        bool landed = OracleObjectMath.UpdateSpeedZ(
            ref _nativeZFixed, ref _nativeSpeedZ, _nayruRecord.NpcJumpGravity);
        _nayruActors[actor].SetScriptDrawOffset(
            landed ? Vector2.Zero : new Vector2(0, _nativeZFixed / 256.0f));
        return landed;
    }

    private bool UpdateNayruRoomPalette(int commandUpdate, int frames)
    {
        int elapsed = commandUpdate + 1;
        float blend = Mathf.Min(16, (elapsed + 1) / 2) / 16.0f;
        _nayruRoom!.SetTemporaryBackgroundPalette(
            _nayruDatabase.DarkBackgroundPalettes, blend);
        if (elapsed < frames)
            return false;
        if (_nayruRoom.TemporaryBackgroundPaletteBlend >= 1.0f)
            Observe("DarkPalette");
        return true;
    }

    private bool UpdateNayruFade(int commandUpdate, int frames, string direction)
    {
        if (commandUpdate == 0)
            _nativeStartAlpha = _nayruFade.Color.A;
        float target = direction == "in" ? 0.0f : direction == "out" ? 1.0f :
            throw new InvalidOperationException($"Unknown Nayru fade direction '{direction}'.");
        float progress = (commandUpdate + 1.0f) / frames;
        _nayruFade.Color = new Color(
            1, 1, 1, Mathf.Lerp(_nativeStartAlpha, target, progress));
        return commandUpdate + 1 >= frames;
    }

    private bool UpdateNayruFlicker(
        CutsceneActorId? actorId,
        int commandUpdate,
        int frames,
        string completedHandler)
    {
        string name = RequireNativeActor(actorId, "Flicker");
        NpcCharacter? actor = null;
        if (_nayruActors.TryGetValue(name, out actor))
            actor.SetScriptVisible((_entities.FrameCounter & 1) != 0);
        if (name == "GhostVeran" && actor is not null &&
            _nayruActors.TryGetActive("HumanVeran", out NpcCharacter human))
        {
            // humanVeran state 1 copies the ghost's visibility byte XOR $80.
            human.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(0x80));
            human.SetScriptVisible(!actor.Visible);
        }
        if (commandUpdate + 1 < frames)
            return false;
        if (actor is not null)
        {
            actor.SetScriptVisible(actor.Active && (name != "GhostVeran" ||
                !string.IsNullOrEmpty(completedHandler)));
            if (name == "GhostVeran")
            {
                // Both var38 zero branches decrement var39; the next
                // native ghost visit resumes its animation clock.
                actor.SetAnimationRate(1);
                if (_nayruActors.TryGetActive("HumanVeran", out NpcCharacter finalHuman))
                    finalHuman.SetScriptVisible(!actor.Visible);
            }
        }
        if (!string.IsNullOrEmpty(completedHandler))
            ((ICutsceneCommandHost)this).RunNativeHandler(completedHandler);
        return true;
    }

    private static string RequireNativeActor(CutsceneActorId? actor, string handler) =>
        actor?.Value ?? throw new InvalidOperationException(
            $"Native cutscene handler '{handler}' requires a typed actor binding.");

    void ICutsceneCommandHost.ScriptEnded() => FinishNayruIntro();

}

internal enum NayruStage
{
    None,
    Crowd,
    BearLead,
    BearMove,
    BearSettle,
    BearText,
    TriggerDelay,
    TriggerText,
    TriggerPostText,
    SingingFadeIn,
    Singing,
    SingingFadeOut,
    Script,
    SingingRequested,
    SingingSetup,
    SingingRestoreRoom
}

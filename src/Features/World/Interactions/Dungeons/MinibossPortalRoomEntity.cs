
namespace Oracles;

/// <summary>INTERAC_MINIBOSS_PORTAL $7e:$00.</summary>
internal sealed class MinibossPortalRoomEntity :
    RoomEntityAdapter<MinibossPortal>, IFixedRoomEntity, IRoomEntityLifetime,
    IScreenTransitionPreloadRoomEntity, IPlayerRestriction, IUpdatesDuringDialogueRoomEntity,
    IUpdatesDuringRoomEntityFreeze, IAlwaysUpdateDuringScreenTransitionRoomEntity
{

    private readonly PlacementRecord _placement;
    private readonly DungeonEntranceInteractionDatabase _data;
    private readonly OracleSaveData? _save;
    private readonly Action<Warp> _warpRequested;
    private readonly Action<int> _soundRequested;
    private readonly Func<IRoomEntity, bool> _isOutgoing;
    private PortalState _state;
    private int _counter;
    private Player? _controlledPlayer;
    private readonly Warp? _caveWarp;
    private readonly bool _requiresItem;
    private readonly NativeScriptInputControl _input;

    internal MinibossPortalRoomEntity(
        MinibossPortal portal,
        PlacementRecord placement,
        DungeonEntranceInteractionDatabase data,
        OracleSaveData? save,
        Action<Warp> warpRequested,
        Action<int> soundRequested,
        Func<IRoomEntity, bool> isOutgoing,
        OracleRuntimeState runtime,
        Warp? caveWarp = null)
        : base(portal, portal.SetTransitionDrawOffset, NativeObjectPool.Interaction)
    {
        _placement = placement;
        _data = data;
        _save = save;
        _warpRequested = warpRequested;
        _soundRequested = soundRequested;
        _isOutgoing = isOutgoing;
        _caveWarp = caveWarp;
        _requiresItem = (placement.X & 0x80) != 0;
        _input = new(runtime);
        portal.TreeExiting += ReleaseControl;
    }

    public bool Finished { get; private set; }
    internal int NativeSubId => _placement.SubId;
    internal int NativeState => Math.Min((int)_state, 3);
    internal int NativeSpinCounter => _counter;
    internal int NativeRadius => _data.PortalRadius;
    private bool ControlsLink => _state is PortalState.Spinning or PortalState.WarpRequested;
    public bool DisablesSword => ControlsLink;
    public bool DisablesItems => ControlsLink;
    public bool DisablesMovement => ControlsLink;
    public bool DisablesMenus => ControlsLink;
    public bool DisablesPlayerContact => ControlsLink;
    public bool PassesNpcs => ControlsLink;
    public bool UpdatesDuringDialogue => _state == PortalState.Initialize;
    public bool UpdatesDuringRoomEntityFreeze => _state == PortalState.Initialize;

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished || _state == PortalState.WarpRequested)
            return;

        if (_state == PortalState.Initialize)
        {
            Initialize(frame.Player);
            return;
        }

        Entity.AdvanceAnimation();
        if (_state == PortalState.WaitForLinkToLeave)
        {
            if (!Touching(frame.Player))
                _state = PortalState.Ready;
            return;
        }
        if (_state == PortalState.Ready)
        {
            if (frame.Player.CanEnterMinibossPortal && Touching(frame.Player))
                BeginSpin(frame.Player);
            return;
        }

        if (_caveWarp is null) frame.Player.CopyNativeObjectPositionHighBytes(Entity.Position);
        frame.Player.ResetLinkInvincibility();
        if (frame.Player.IsDying) return;
        if ((frame.Counter & 0x03) == 0)
            frame.Player.Face(NextClockwise(frame.Player.FacingVector));
        _counter--;
        if (_counter != 0)
            return;

        if (_caveWarp is { } caveWarp)
        {
            _state = PortalState.WarpRequested;
            _warpRequested(caveWarp);
            return;
        }
        PortalPair destination =
            _data.PortalPairFor(_placement.Dungeon);
        int destinationRoom = _placement.Room == destination.MinibossRoom
            ? destination.EntranceRoom
            : destination.MinibossRoom;
        _state = PortalState.WarpRequested;
        _warpRequested(new Warp(
            _placement.Group,
            _placement.Room,
            _data.PortalPosition,
            0,
            _data.PortalSourceTransition,
            _placement.Group,
            destinationRoom,
            _data.PortalPosition,
            _data.PortalDestinationParameter,
            _data.PortalDestinationTransition,
            // writes wWarpTransition2=$03 directly after SND_TELEPORT;
            // Link never runs warpTransition2's SND_ENTERCAVE.
            DirectFadeOut: true));
    }

    // The incoming restricted interaction pass really executes state zero,
    // including the touch check; the following normal visit must animate
    // rather than run the state-zero initializer a second time.
    public ScreenTransitionPresentation PrepareForScreenTransition(
        ICollection<RoomEntitySpawn> spawns) =>
        throw new InvalidOperationException("INTERAC $7e preload requires its live Link owner.");

    public ScreenTransitionPresentation PrepareForScreenTransition(Player? player,
        ICollection<RoomEntitySpawn> spawns) =>
        Initialize(player ?? throw new InvalidOperationException("INTERAC $7e preload lost its live Link owner."))
            ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;

    private bool Initialize(Player player)
    {
        if (_state != PortalState.Initialize) return Entity.Visible;
        if (!PreparePresentation()) return false;
        _state = Touching(player) ? PortalState.WaitForLinkToLeave : PortalState.Ready;
        return true;
    }

    public void UpdateDuringScreenTransition(RoomEntityFrame frame)
    {
        // interactionDeleteAndRetIfEnabled02 deletes only outgoing slots;
        // incoming portals waiting for ROOMFLAG_ITEM remain in state $00.
        if (_caveWarp is not null && _state == PortalState.Initialize && _isOutgoing(this)) Finished = true;
    }

    private bool PreparePresentation()
    {
        if (Finished)
            return false;
        if (_caveWarp is not null)
        {
            if (_requiresItem && _save?.HasRoomFlag(_placement.Group, _placement.Room, OracleSaveData.RoomFlagItem) != true)
                return false;
        }
        else if (_save?.HasRoomFlag(_placement.Group, _data.PortalPairFor(_placement.Dungeon).MinibossRoom,
                OracleSaveData.RoomFlag80) != true)
        {
            Finished = true;
            return false;
        }
        Entity.ShowNativePortal();
        Entity.QueueRedraw();
        return true;
    }


    private void BeginSpin(Player player)
    {
        player.ResetLinkInvincibility();
        player.CopyNativeObjectPositionHighBytes(Entity.Position);
        player.RequestState08Control(this);
        // INTERAC$7e @state1 writes w1Link.visible=$82 immediately,
        // before Link consumes the state08 request on his next visit.
        player.PublishNativeLinkVisibility(0x82);
        _controlledPlayer = player;
        _state = PortalState.Spinning;
        _counter = _data.PortalSpinUpdates;
        _input.SetDisabledObjects(1);
        _soundRequested(_data.PortalSound);
    }

    private bool Touching(Player player) => player.OverlapsMinibossPortal(
        new Rect2(Entity.Position - Vector2.One * _data.PortalRadius, Vector2.One * (_data.PortalRadius * 2)));

    private void ReleaseControl()
    {
        _input.Cancel();
        if (_controlledPlayer?.IsCutsceneControlOwner(this) == true)
        {
            _controlledPlayer.SetScriptedLinkAnimationMode(null);
            _controlledPlayer.EndCutsceneControl(this);
        }
        _controlledPlayer = null;
    }

    private static Vector2I NextClockwise(Vector2I direction) =>
        direction == Vector2I.Up ? Vector2I.Right
        : direction == Vector2I.Right ? Vector2I.Down
        : direction == Vector2I.Down ? Vector2I.Left
        : Vector2I.Up;
}

internal enum PortalState
{
    Initialize,
    Ready,
    WaitForLinkToLeave,
    Spinning,
    WarpRequested
}

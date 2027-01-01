
namespace Oracles;

/// <summary>INTERAC_MOVING_SIDESCROLL_PLATFORM $a1 follows the selected game's movement script.</summary>
internal sealed partial class MovingSideScrollPlatformRoomEntity :
    DungeonInteractionVisualEntity,
    IRoomEntity, IFixedRoomEntity, IPlayerRideableRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
    IScreenTransitionPreloadRoomEntity, INativeObjectGraphicsInitialization
{
    internal int NativeId => _belt is null ? InteractionId.MovingSideScrollPlatform : SeasonsInteractionId.Conveyor;
    bool INativeObjectGraphicsInitialization.GraphicsOnlyOnRoomArrival => false;
    byte? INativeObjectGraphicsInitialization.PendingGraphicsHeader => !_initialized
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(NativeId, _record.SubId) : null;
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    private readonly MovingSideScrollPlatformRecord _record;
    private Vector2 _precisePosition;
    private readonly byte[]? _belt;
    private int _commandIndex;
    private int _angle;
    private int _waitCounter;
    private bool _initialized;
    private bool _linkRiding;
    private readonly OracleRuntimeState _movementMemory;
    private readonly MovingPlatformRidingState _riding;

    public Node2D Node => this;
    bool IPlayerRideableRoomEntity.LinkRiding => _linkRiding;
    internal bool LinkRiding => _linkRiding;
    internal int CommandIndex => _commandIndex;
    internal MovingSideScrollPlatformRecord MovementRecord => _record;
    internal MovingSideScrollPlatformCommand CurrentCommand => _record.Commands[_commandIndex];
    internal int NativeState => !_initialized ? 0 : CurrentCommand.Direction switch
    {
        MovingSideScrollPlatformDirection.Up => 8,
        MovingSideScrollPlatformDirection.Right => 9,
        MovingSideScrollPlatformDirection.Down => 10,
        MovingSideScrollPlatformDirection.Left => 11,
        _ => 12
    };
    internal int NativeMovementAngle => _angle;
    internal int WaitCounter => _waitCounter;
    internal int CurrentAnimationIndex => AnimationIndex;
    internal Vector2 PrecisePosition => _precisePosition;
    public bool UpdatesDuringDialogue => !_initialized;
    // $a1 never sets the always-update bit. Only state zero is admitted
    // when updateInteractions samples wDisabledObjects bit 1.
    public bool UpdatesDuringRoomEntityFreeze => !_initialized;

    internal MovingSideScrollPlatformRoomEntity(
        Vector2 position,
        MovingSideScrollPlatformRecord record,
        DungeonInteractionVisual visual, OracleRuntimeState memory, MovingPlatformRidingState riding, byte[]? belt = null)
    {
        AssetRoot = visual.AssetRoot;
        _movementMemory = memory;
        _riding = riding;
        _record = record;
        _belt = belt;
        Name =
            $"MovingSideScrollPlatform_{record.SubId:x2}_{position.X}_{position.Y}";
        ZIndex = ObjectDrawPriority.BehindLinkZIndex; // state 0: objectSetVisible82.
        // directions $01-$03 use 48-pixel OAM layouts. The fixed 32x32
        // compositor clips their long axis and makes the source collision
        // radii appear oversized, so preserve the complete positioned frame.
        InitializeVisual(
            visual,
            position,
            record.Direction,
            positionedOam: true);
        _precisePosition = position;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
        => Advance(frame.Player);

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns) =>
        throw new InvalidOperationException("INTERAC $a1 preload requires live Link for state0 contact checks.");

    public ScreenTransitionPresentation PrepareForScreenTransition(Player? player, ICollection<RoomEntitySpawn> spawns)
    {
        if (player is null)
            throw new InvalidOperationException("INTERAC $a1 preload requires live Link for state0 contact checks.");
        if (!_initialized) Advance(player);
        return ScreenTransitionPresentation.Visible;
    }

    private void Advance(Player player)
    {
        if (_belt != null && _initialized) AdvanceAnimation();
        bool wasLinkRiding = _linkRiding;
        UpdateRiding(player);
        if (_linkRiding && !wasLinkRiding)
        {
            player.SynchronizeMovingPlatformSubpixels(
                _precisePosition);
        }
        if (!_initialized)
        {
            // objectLoadMovementScript falls through to the first command on
            // state zero, but interactionCodea1 does not apply speed until
            // the following update.
            _initialized = true;
            LoadCurrentCommand();
            ResolveContact(player);
            return;
        }

        MovingSideScrollPlatformCommand command = _record.Commands[_commandIndex];
        if (command.Direction == MovingSideScrollPlatformDirection.Wait)
        {
            if (--_waitCounter == 0)
                AdvanceCommand();
            ResolveContact(player);
            return;
        }

        bool shouldMove = ShouldMove(command);
        if (shouldMove)
        {
            // interactionCodea1 carries Link before objectApplySpeed for
            // right/down/left. Upward platforms instead push him from
            // sidescrollingPlatformCommon after the platform has moved.
            if (_riding.IsOwner(this) &&
                (_belt == null ? command.Direction != MovingSideScrollPlatformDirection.Up : command.Direction == MovingSideScrollPlatformDirection.Down))
            {
                player.ApplySideScrollMovingPlatformVelocity(
                    _record.Speed,
                    _angle);
            }
            Position = NativeObjectMovement.ApplySpeed(
                _movementMemory, ref _precisePosition,
                _record.Speed,
                _angle);
            if (_belt != null && _riding.IsOwner(this))
            {
                int offset = ((_angle >> 2) + _record.Direction) * 2;
                player.ApplySideScrollMovingPlatformVelocity(_belt[offset + 1], _belt[offset]);
            }
        }
        else
        {
            if (command.Direction is MovingSideScrollPlatformDirection.Up or
                MovingSideScrollPlatformDirection.Down)
            {
                SetCoordinateHigh(horizontal: false, command.Endpoint);
            }
            else
            {
                SetCoordinateHigh(horizontal: true, command.Endpoint);
            }
            Position = OracleObjectMath.ToPixelPosition(_precisePosition);
            AdvanceCommand();
            if (_riding.IsOwner(this))
            {
                // sidescrollPlatformFunc_5bfc copies both low bytes after
                // objectRunMovementScript selects the next command.
                player.SynchronizeMovingPlatformSubpixels(
                    _precisePosition);
            }
        }

        ResolveContact(player);
    }

    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) =>
        SetTransitionDrawOffset(offset);

    private bool ShouldMove(MovingSideScrollPlatformCommand command) =>
        command.Direction switch
        {
            MovingSideScrollPlatformDirection.Up =>
                command.Endpoint < Mathf.FloorToInt(_precisePosition.Y),
            MovingSideScrollPlatformDirection.Right =>
                Mathf.FloorToInt(_precisePosition.X) < command.Endpoint,
            MovingSideScrollPlatformDirection.Down =>
                Mathf.FloorToInt(_precisePosition.Y) < command.Endpoint,
            MovingSideScrollPlatformDirection.Left =>
                command.Endpoint < Mathf.FloorToInt(_precisePosition.X),
            _ => false
        };

    private void AdvanceCommand()
    {
        _commandIndex = (_commandIndex + 1) % _record.Commands.Length;
        LoadCurrentCommand();
    }

    private void LoadCurrentCommand()
    {
        MovingSideScrollPlatformCommand command = _record.Commands[_commandIndex];
        if (command.Direction == MovingSideScrollPlatformDirection.Wait)
        {
            _waitCounter = command.Endpoint;
            return;
        }
        _angle = command.Direction switch
        {
            MovingSideScrollPlatformDirection.Up => ObjectAngle.Up,
            MovingSideScrollPlatformDirection.Right => ObjectAngle.Right,
            MovingSideScrollPlatformDirection.Down => ObjectAngle.Down,
            MovingSideScrollPlatformDirection.Left => ObjectAngle.Left,
            _ => throw new InvalidOperationException(
                $"Unsupported side-platform direction {command.Direction}.")
        };
    }

    private void ResolveContact(Player player)
    {
        player.ResolveSideScrollPlatformContact(
            Position,
            _record.RadiusY,
            _record.RadiusX,
            _angle,
            _riding.IsOwner(this));
        QueueRedraw();
    }

    private void SetCoordinateHigh(bool horizontal, int coordinate)
    {
        if (horizontal)
        {
            _precisePosition.X =
                coordinate +
                (_precisePosition.X - Mathf.Floor(_precisePosition.X));
        }
        else
        {
            _precisePosition.Y =
                coordinate +
                (_precisePosition.Y - Mathf.Floor(_precisePosition.Y));
        }
    }

    private void UpdateRiding(Player player)
    {
        // interactionCodea1 checks riding before state0 initializes the
        // collision radii. Fresh native interaction memory still has zeroes.
        _linkRiding = player.CheckSideScrollPlatformRide(
            Position,
            _initialized ? _record.RadiusY : 0,
            _initialized ? _record.RadiusX : 0);
        _riding.PublishSideScroll(this, _linkRiding);
    }
}

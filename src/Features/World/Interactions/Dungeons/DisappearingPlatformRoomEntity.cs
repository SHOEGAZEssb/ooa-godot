namespace Oracles;

/// <summary>INTERAC $a3 cycles through the selected game's solid, flickering and hidden phases.</summary>
internal sealed partial class DisappearingPlatformRoomEntity : DungeonInteractionVisualEntity,
    IRoomEntity, IFixedRoomEntity, IPlayerRideableRoomEntity, IScreenTransitionPreloadRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    private const int Solid = 1, Disappearing = 2, HiddenPhase = 3, Appearing = 4;
    private const int Radius = 8;
    private readonly DisappearingPlatformData _data;
    private readonly RoomEntityManager _owner;
    private readonly (int State, int Timer) _initial;
    private int _phase, _timer;
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    public Node2D Node => this;
    public bool LinkRiding { get; private set; }
    internal int Phase => _phase;
    internal int WaitCounter => _timer;
    public bool UpdatesDuringDialogue => _phase == 0;
    public bool UpdatesDuringRoomEntityFreeze => _phase == 0;
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);

    internal DisappearingPlatformRoomEntity(NativeObjectInstruction source, DisappearingPlatformData data, RoomEntityManager owner)
    {
        _owner = owner;
        _data = data;
        _initial = data.Phase(source.SubId);
        InitializeVisual(data.Visual, new(source.X, source.Y));
        ZIndex = ObjectDrawPriority.FromVisible(0x83);
        Visible = false;
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns) =>
        throw new InvalidOperationException("INTERAC $a3 preload requires live Link for state0 contact checks.");

    public ScreenTransitionPresentation PrepareForScreenTransition(Player? player, ICollection<RoomEntitySpawn> spawns)
    {
        if (player is null)
            throw new InvalidOperationException("INTERAC $a3 preload requires live Link for state0 contact checks.");
        if (_phase == 0) Advance(player);
        return Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
        => Advance(frame.Player);

    private void Advance(Player player)
    {
        // only state 3 skips contact. Its local rider byte survives, but it publishes no ride.
        if (_phase != HiddenPhase)
        {
            int radius = _phase == 0 ? 0 : Radius;
            bool wasRiding = LinkRiding;
            LinkRiding = player.CheckSideScrollPlatformRide(Position, radius, radius);
            _owner.PlatformRiding.PublishSideScroll(this, LinkRiding);
            if (LinkRiding && !wasRiding) player.SynchronizeMovingPlatformSubpixels(Position);
            player.ResolveSideScrollPlatformContact(Position, radius, radius, ObjectAngle.Up, _owner.PlatformRiding.IsOwner(this));
        }
        if (_phase == 0)
        {
            (_phase, _timer) = _initial;
            Visible = _phase == Solid;
            return;
        }
        if (--_timer != 0)
        {
            if (_phase is Disappearing or Appearing) Visible = !Visible;
            return;
        }
        switch (_phase)
        {
            case Solid: (_phase, _timer) = (Disappearing, _data.FlickerUpdates); break;
            case Disappearing: (_phase, _timer) = (HiddenPhase, _data.HiddenUpdates); Visible = false; break;
            case HiddenPhase:
                (_phase, _timer) = (Appearing, _data.FlickerUpdates);
                _owner.OnSoundRequested(SoundId.SndMysterySeed);
                break;
            case Appearing: (_phase, _timer) = (Solid, _data.SolidUpdates); Visible = true; break;
            default: throw new InvalidOperationException($"INTERAC $a3 invalid state ${_phase:x2}.");
        }
    }
}

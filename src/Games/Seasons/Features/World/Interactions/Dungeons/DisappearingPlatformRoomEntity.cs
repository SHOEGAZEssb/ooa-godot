namespace Oracles;

// interactionCodea3. Only state 3 suppresses collision, even on invisible flicker frames.
internal sealed partial class DisappearingPlatformRoomEntity : DungeonInteractionVisualEntity,
    IRoomEntity, IFixedRoomEntity, IPlayerRideableRoomEntity, IScreenTransitionPreloadRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    private const int Solid = 1, Disappearing = 2, HiddenPhase = 3, Appearing = 4;
    private const int Radius = 8, SolidUpdates = 120, HiddenUpdates = 150, FlickerUpdates = 30;
    private readonly RoomEntityManager _owner;
    private readonly (int State, int Timer) _initial;
    private int _phase, _timer;
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    public Node2D Node => this;
    public bool LinkRiding { get; private set; }
    public bool UpdatesDuringDialogue => _phase == 0;
    public bool UpdatesDuringRoomEntityFreeze => _phase == 0;
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);

    internal DisappearingPlatformRoomEntity(NativeObjectInstruction source, DancingDragonData data, RoomEntityManager owner)
    {
        _owner = owner;
        _initial = data.Phase(source.SubId);
        InitializeVisual(data.Platform, new(source.X, source.Y));
        ZIndex = ObjectDrawPriority.FromVisible(0x83);
        Visible = false;
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (_phase == 0) InitializePhase();
        return Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    private void InitializePhase()
    {
        (_phase, _timer) = _initial;
        Visible = _phase == Solid;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (_phase == 0) { InitializePhase(); return; }
        if (_phase != HiddenPhase)
        {
            bool wasRiding = LinkRiding;
            LinkRiding = frame.Player.CheckSideScrollPlatformRide(Position, Radius, Radius);
            _owner.PlatformRiding.PublishSideScroll(this, LinkRiding);
            if (LinkRiding && !wasRiding) frame.Player.SynchronizeMovingPlatformSubpixels(Position);
            frame.Player.ResolveSideScrollPlatformContact(Position, Radius, Radius, ObjectAngle.Up, LinkRiding);
        }
        else LinkRiding = false;
        if (--_timer != 0)
        {
            if (_phase is Disappearing or Appearing) Visible = !Visible;
            return;
        }
        switch (_phase)
        {
            case Solid: (_phase, _timer) = (Disappearing, FlickerUpdates); break;
            case Disappearing: (_phase, _timer) = (HiddenPhase, HiddenUpdates); Visible = false; break;
            case HiddenPhase:
                (_phase, _timer) = (Appearing, FlickerUpdates);
                _owner.OnSoundRequested(SoundId.SndMysterySeed);
                break;
            case Appearing: (_phase, _timer) = (Solid, SolidUpdates); Visible = true; break;
            default: throw new InvalidOperationException($"INTERAC $a3 invalid state ${_phase:x2}.");
        }
    }
}

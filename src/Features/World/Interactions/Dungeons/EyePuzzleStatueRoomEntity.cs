
namespace Oracles;

// statueEyeball.s:$e2:$04: one counter/RNG consumer per physical slot.
internal sealed class EyePuzzleStatueRoomEntity(StatueEyeball eye, RoomEntityManager owner)
    : RoomEntityAdapter<StatueEyeball>(eye, eye.SetTransitionDrawOffset, NativeObjectPool.Interaction),
        IFixedRoomEntity, IScreenTransitionPreloadRoomEntity,
        IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, INativeObjectGraphicsInitialization
{
    bool INativeObjectGraphicsInitialization.GraphicsOnlyOnRoomArrival => false;
    byte? INativeObjectGraphicsInitialization.PendingGraphicsHeader => Entity.PendingGraphicsHeader;

    private int _counter;
    private bool _spinning, _stopped;
    internal int NativeState => !Entity.Initialized ? 0 : _stopped ? 2 : 1;
    internal int NativeSubstate => _spinning ? EyePuzzleDatabase.For(AssetRoot).SpinUpdates : 0;
    internal int NativeCounter => _counter;
    public bool UpdatesDuringDialogue => !Entity.Initialized;
    public bool UpdatesDuringRoomEntityFreeze => !Entity.Initialized;
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!Entity.Initialized) { Entity.PrepareForScreenTransition(); return; }
        if (_stopped) { Entity.Visible = true; return; }
        if (!_spinning)
        {
            _spinning = true;
            _counter = EyePuzzleDatabase.For(AssetRoot).SpinUpdates;
            return;
        }
        if (--_counter == 0)
        {
            _stopped = true;
            int direction;
            do { direction = owner.IncrementNativeFrameCounter() & 3; }
            while (direction == EyePuzzleDatabase.For(AssetRoot).CorrectDirection(owner.RuntimeState));
            Entity.SetLookingDirection(direction * 2);
        }
        else if ((owner.FrameCounter & 3) == 0)
            Entity.SetLookingDirection(owner.NextRandomValue() & 7);
    }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Entity.PrepareForScreenTransition();
        return ScreenTransitionPresentation.Visible;
    }
}

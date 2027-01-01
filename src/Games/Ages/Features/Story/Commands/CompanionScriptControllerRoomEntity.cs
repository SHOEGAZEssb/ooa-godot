
namespace Oracles;

// companionScripts.s: hidden INTERAC $71 controllers share state-zero
// admission, freeze eligibility, and later script dispatch.
internal abstract class CompanionScriptControllerRoomEntity
    : INativeInteractionRoomEntity, IFixedRoomEntity, IRoomEntityLifetime,
      IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, IScreenTransitionPreloadRoomEntity
{
    internal int State { get; private set; }
    public Node2D? PresentationNode => null;
    public bool Finished { get; private set; }
    public bool UpdatesDuringDialogue => State == 0;
    public bool UpdatesDuringRoomEntityFreeze => State == 0;
    public void SetTransitionDrawOffset(Vector2 offset) { }

    protected abstract bool InitializeController();
    protected abstract bool AdvanceController();

    private void Dispatch()
    {
        if (Finished) return;
        if (State == 0)
        {
            State = 1;
            Finished = !InitializeController();
            return;
        }
        Finished = !AdvanceController();
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Dispatch();
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    { Dispatch(); return ScreenTransitionPresentation.Hidden; }
}

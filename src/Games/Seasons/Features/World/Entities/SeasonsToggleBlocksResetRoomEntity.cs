namespace Oracles;

// miscPuzzles.s: interactionCodedc_subidB clears the orb byte on its first
// interaction pass, including the state-zero pass during a scroll.
internal sealed class SeasonsToggleBlocksResetRoomEntity(OracleRuntimeState memory) :
    INativeInteractionRoomEntity, IFixedRoomEntity, IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity
{
    internal const int SubId = 0x0b;
    public Node2D? PresentationNode => null;
    public bool Finished { get; private set; }
    public bool NativeInitializationPending => !Finished;
    public void SetTransitionDrawOffset(Vector2 offset) { }

    private void Reset()
    {
        memory.SetField("wToggleBlocksState", 0);
        Finished = true;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Reset();

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Reset();
        return ScreenTransitionPresentation.Hidden;
    }
}

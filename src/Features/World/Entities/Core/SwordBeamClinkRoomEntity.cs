
namespace Oracles;

/// <summary>
/// Fixed-update owner for INTERAC_CLINK effects allocated by sword beams and
/// enemy collision effects.
/// </summary>
internal sealed class SwordBeamClinkRoomEntity(ClinkEffect clink, Action? initializeOnUpdate = null)
    : RoomEntityAdapter<ClinkEffect>(clink, static _ => { }, NativeObjectPool.Interaction),
        IFixedRoomEntity, IRoomEntityLifetime,
        IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
        IAlwaysUpdateDuringScreenTransitionRoomEntity, IScreenTransitionPreloadRoomEntity, INativeInteractionCounter2RoomEntity
{
    // INTERAC$07 shares breakTileDebris.s; counter2 is unused by its handler.
    internal byte Counter2Alias { get; private set; }
    public void WriteCounter2Alias(int value) => Counter2Alias = unchecked((byte)value);
    private Action? _initializeOnUpdate = initializeOnUpdate;
    internal int NativeState => Entity.ElapsedFrames == 0 ? 0 : 1;
    // All native clink producers pass subids $00/$01/$80/$81. Their bit1 is
    // clear, so breakTileDebris state0 sets the always-update bit.
    internal int NativeEnabled(bool outgoing) => (outgoing ? 2 : 1) | (NativeState == 1 ? 0x80 : 0);
    public bool Finished => Entity.Finished;
    public void UpdateDuringScreenTransition(RoomEntityFrame frame) => Advance();
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.ElapsedFrames == 0) Advance();
        return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }
    public void UpdateFrame(
        RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
        => Advance();

    private void Advance()
    {
        if (_initializeOnUpdate is { } initialize)
        {
            _initializeOnUpdate = null;
            Entity.Visible = true;
            initialize();
        }
        Entity.AdvanceFrameForEntityManager();
    }
}

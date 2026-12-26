namespace Oracles;

/// <summary>INTERAC_CARPENTER $9a:$ff: a placed, graphics-free state-zero controller.</summary>
internal sealed class CarpenterExitRoomEntity(RoomEventContext context, CarpenterDatabase data) :
    INativeInteractionRoomEntity, IFixedRoomEntity, IRoomEntityLifetime,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
    IScreenTransitionPreloadRoomEntity
{
    private NativeInteractionState? _state;
    private OracleRuntimeState Memory => context.Entities.RuntimeState;
    public Node2D? PresentationNode => null;
    public bool Finished { get; private set; }
    // carpenter.s @runSubidFF returns without changing state.
    public bool NativeInitializationPending => !Finished;
    public bool UpdatesDuringDialogue => !Finished;
    public bool UpdatesDuringRoomEntityFreeze => !Finished;

    public void BindNativeInteractionSlot(int slot)
    {
        _state = new(Memory, slot);
        _state.Clear();
        _state[0x40] = 1;
        _state[0x41] = AgesInteractionId.Carpenter;
        _state[0x42] = 0xff;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        var save = context.Rooms.SaveData;
        if (save.HasGlobalFlag(data.Constant("bridge-flag")) ||
            (save.IsLinkedGame && !save.HasGlobalFlag(data.Constant("zelda-flag"))))
        {
            Delete();
            return;
        }
        // No interactionInitGraphics call for the sentinel; the native
        // state-zero handler polls only outside the scrolling object pass.
        if (Memory.ReadWramByte(data.Constant("state-address")) == 0 ||
            (Memory.ReadField("wScrollMode") & 0x0e) != 0) return;
        var state = _state!;
        if (state[0x7f] != 0)
            CompanionRuntimeState.SetMountingLock(Memory, --state[0x7f]);
        if (state[0x45] == 1)
        {
            if (context.DialogueOpen || !context.TryTakeDialogueChoice(out int choice)) return;
            if (choice != 1)
            {
                int address = data.Constant("state-address");
                for (int i = 0; i < 0x10; i++) Memory.SetWramByte(address + i, 0);
                Delete();
                return;
            }
            frame.Player.ApplyInteractionInvincibility(data.Constant("exit-invincibility"));
            state[0x7f] = data.Constant("mount-lock-frames");
            CompanionRuntimeState.SetMountingLock(Memory, state[0x7f]);
            frame.Player.SetNativeCutsceneAngle(ObjectAngle.Right, updateFacing: false);
            state[0x45] = 0;
            var mounted = context.Entities.PlayerScreenTransitionOwner;
            if (mounted is not null)
            {
                mounted.SetScreenTransitionBoundaryCoordinate(true, data.Constant("exit-push-x"), frame.Player);
                if (mounted is RickyCompanionRoomEntity ricky) ricky.StopAtCarpenterSearchBoundary();
                if (mounted is DimitriCompanionRoomEntity dimitri) dimitri.StopAtCarpenterSearchBoundary();
            }
            else frame.Player.SetNativeCutsceneCoordinates(
                (byte)OracleObjectPosition.HighByte(frame.Player.Position.Y), (byte)data.Constant("exit-push-x"));
            return;
        }
        Vector2 position = context.Entities.PlayerScreenTransitionOwner?.ScreenTransitionPosition ?? frame.Player.Position;
        if (OracleObjectPosition.HighByte(position.X) > data.Constant("exit-boundary") || context.DialogueOpen) return;
        state[0x45] = 1;
        context.ShowChoiceDialogue(data.LeaveMessage, sourceTextId: data.LeaveTextId);
    }

    private void Delete()
    {
        Finished = true;
        _state?.Clear();
    }

    public void ReleaseNativeInteractionSlot()
    {
        if (_state is not null && _state[0x7f] != 0)
            CompanionRuntimeState.SetMountingLock(Memory, 0);
        Delete();
    }

    public void SetTransitionDrawOffset(Vector2 offset) { }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns) => ScreenTransitionPresentation.Hidden;
    public ScreenTransitionPresentation PrepareForScreenTransition(Player? player, ICollection<RoomEntitySpawn> spawns)
    {
        if (player is not null && !Finished)
            UpdateFrame(new(player, context.Entities.FrameCounter, false, null), spawns);
        return ScreenTransitionPresentation.Hidden;
    }
}

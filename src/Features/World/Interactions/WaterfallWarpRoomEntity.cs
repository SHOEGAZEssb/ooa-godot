
namespace Oracles;

internal sealed partial class WaterfallWarpRoomEntity(WaterfallWarpRecord record,
    OracleSaveData save, OracleRuntimeState runtime, Func<bool> riding, Action<Warp> warpRequested)
    : Node2D, INativeInteractionRoomEntity, IFixedRoomEntity, IPlayerRestriction, IRoomEntityLifetime,
        IAlwaysUpdateDuringScreenTransitionRoomEntity, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    public Node2D Node => this;
    public bool Finished { get; private set; }
    internal int State { get; private set; }
    // updateInteractions' restricted pass still dispatches state zero; the
    // cave exit then sets enabled bit 7 and remains admitted.
    public bool NativeInitializationPending => !Finished && State == 0;
    public bool UpdatesDuringDialogue => !Finished && record.Subid == 2 && State != 0;
    public bool UpdatesDuringRoomEntityFreeze => UpdatesDuringDialogue;
    public void UpdateDuringScreenTransition(RoomEntityFrame frame)
    {
        if (NativeInitializationPending || UpdatesDuringDialogue) Advance(frame.Player);
    }
    internal WaterfallWarpRecord Record => record;
    public bool DisablesSword => false;
    public bool DisablesScreenTransitions => !Finished && record.Subid == 2;
    public bool DisablesWarpTiles => !Finished && record.Subid == 1 && State == 2;
    public void SetTransitionDrawOffset(Vector2 offset) { }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Advance(frame.Player);

    private void Advance(Player player)
    {
        if (Finished) return;
        bool colliding = record.Subid == 1 && TouchingLink(runtime, player, record.Position, record.Radii);
        if (State == 0)
        {
            if (record.Subid == 1 && save.ReadField("wAnimalCompanion") != SpecialObjectId.Dimitri)
            { Finished = true; return; }
            State = record.Subid == 1 && !colliding ? 2 : 1;
            return;
        }
        if (record.Subid == 1 && State == 1)
        {
            if (!colliding) State = 2;
            return;
        }
        if (!riding() || !CompanionRuntimeState.IsActive(runtime, SpecialObjectId.Dimitri)) return;
        if (record.Subid == 1 ? !colliding :
            !player.AcceptsRoomEntityContact || CompanionRuntimeState.Read(runtime).Position.Y < record.ExitY) return;
        Finished = true;
        warpRequested(record.Warp);
    }

    internal static bool TouchingLink(OracleRuntimeState memory, Player player, Vector2 center, Vector2 radii) =>
        NativeLinkObjectContact.TouchingNotDeadOrGrabbing(memory, player, new(center - radii, radii * 2), 0);
}

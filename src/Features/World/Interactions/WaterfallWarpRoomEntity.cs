
namespace Oracles;

internal sealed partial class WaterfallWarpRoomEntity(WaterfallWarpRecord record,
    OracleSaveData save, OracleRuntimeState runtime, Func<bool> riding, Action<Warp> warpRequested)
    : Node2D, IRoomEntity, IFixedRoomEntity, IPlayerRestriction, IRoomEntityLifetime
{
    public Node2D Node => this;
    public bool Finished { get; private set; }
    internal int State { get; private set; }
    public bool DisablesSword => false;
    public bool DisablesScreenTransitions => !Finished && record.Subid == 2;
    public bool DisablesWarpTiles => !Finished && record.Subid == 1 && State == 2;
    public void SetTransitionDrawOffset(Vector2 offset) { }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        Player player = frame.Player;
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

    // bank0.objectCheckCollidedWithLink_notDeadAndNotGrabbing indexes the controlled
    // body, including its own radii and height, before the rider copy at frame end.
    internal static bool TouchingLink(OracleRuntimeState memory, Player player, Vector2 center, Vector2 radii)
    {
        const int blockedGrabMask = 0xbe, heightRadius = 7;
        if (player.IsDying || memory.ReadField("wLinkDeathTrigger") != 0 ||
            (memory.ReadField("wLinkGrabState") & blockedGrabMask) != 0) return false;
        Rect2 bounds = new(center - radii, radii * 2);
        if (!CompanionRuntimeState.ControlsLink(memory))
            return RoomEntityManager.ObjectCollisionZOverlaps(player.ObjectZHigh, 0, heightRadius) &&
                Player.EnemyCollisionOverlaps(player.Position, bounds);
        Vector2 position = CompanionRuntimeState.Read(memory).Position;
        Vector2 radius = new(memory.ReadWramByte(0xd127), memory.ReadWramByte(0xd126));
        return RoomEntityManager.ObjectCollisionZOverlaps(memory.ReadWramByte(0xd10f), 0, heightRadius) &&
            RoomEntityManager.ObjectCollisionXYOverlaps(bounds, new(position - radius, radius * 2));
    }
}

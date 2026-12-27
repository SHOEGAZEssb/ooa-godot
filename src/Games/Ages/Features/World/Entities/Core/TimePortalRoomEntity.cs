
namespace Oracles;

internal sealed class TimePortalRoomEntity(TimePortal portal, Action<TimePortal> entered, RoomEntityManager owner)
    : RoomEntityAdapter<TimePortal>(portal, portal.SetTransitionDrawOffset, NativeObjectPool.Interaction),
        IFixedRoomEntity, ILinkContactEntity,
        IUpdatesDuringDialogueRoomEntity, IRoomEntityLifetime,
        IScreenTransitionPreloadRoomEntity, IUpdatesDuringRoomEntityFreeze,
        INativeInteractionRoomEntity, INativeObjectGraphicsInitialization
{
    // INTERAC $e1 sets enabled bit 7. Temporary INTERAC $de does not;
    // it receives only the ordinary state-zero exception under text/$02.
    public bool UpdatesDuringDialogue => !Entity.Temporary || Entity.NativeInitializationPending;
    public bool UpdatesDuringRoomEntityFreeze => UpdatesDuringDialogue;
    public bool Finished => Entity.Entered || Entity.Expired;
    public bool NativeInitializationPending => Entity.NativeInitializationPending;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => Entity.PendingGraphicsHeader;
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.Temporary)
        {
            owner.RuntimeState.SetWramByte(AgesWramAddress.wcddd, 2);
            // The original state-zero duplicate scan only checks lower
            // physical slots; higher duplicates can survive until visited.
            int slot = owner.InteractionSlots.RequireIndex(this);
            if (Entity.NativeInitializationPending && !Entity.TemporaryMenuDisabled &&
                owner.InteractionSlots.OccupiedSlots().Any(entry => entry.Index < slot &&
                    entry.Entity.PresentationNode is TimePortal { Temporary: true }))
            {
                Entity.ExpireTemporary();
                return;
            }
        }
        Entity.UpdateFrame(frame.Counter, frame.Player);
    }
    public ScreenTransitionPresentation PrepareForScreenTransition(
        ICollection<RoomEntitySpawn> spawns) =>
        Entity.PrepareForScreenTransition();
    public void HandleLinkContact(Player player)
    {
        if (player.AcceptsTimePortalContact && Entity.CheckLinkContact(player.Position))
            entered(Entity);
    }
}

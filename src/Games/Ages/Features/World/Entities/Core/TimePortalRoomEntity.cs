
namespace Oracles;

internal sealed class TimePortalRoomEntity(TimePortal portal, Action<TimePortal> entered, RoomEntityManager owner)
    : RoomEntityAdapter<TimePortal>(portal, portal.SetTransitionDrawOffset, NativeObjectPool.Interaction),
        IFixedRoomEntity,
        IUpdatesDuringDialogueRoomEntity, IRoomEntityLifetime,
        IScreenTransitionPreloadRoomEntity, IUpdatesDuringRoomEntityFreeze,
        INativeInteractionRoomEntity, INativeObjectGraphicsInitialization
{
    private NativeInteractionState? _slot;

    public void BindNativeInteractionSlot(int slot)
    {
        _slot = new(owner.RuntimeState, slot);
        // getFreeInteractionSlot sets enabled to $01 at allocation,
        // before either portal's state-zero handler runs.
        _slot[0x40] = 1;
    }

    public void ReleaseNativeInteractionSlot()
    {
        // interactionDelete / clearObjectsWithEnabled2 clear the physical page.
        _slot?.Clear();
        _slot = null;
    }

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
                DeleteExpiredPortal();
                return;
            }
        }
        bool initializing = Entity.NativeInitializationPending;
        // $e1 state3 and $de state2 test contact in their own INTERACTION
        // visit. interactionBeginTimewarp copies Link's position and sets
        // the gates before any later interaction receives its update.
        bool contactVisit = Entity.NativeState == (Entity.Temporary ? 2 : 3);
        Entity.UpdateFrame(frame.Counter, frame.Player);
        if (Entity.Expired)
        {
            DeleteExpiredPortal();
            return;
        }
        if (initializing) PublishPlacedAlwaysUpdate();
        if (contactVisit && !Entity.TemporaryMenuDisabled &&
            !owner.LinkCollisionsAndMenuDisabled && !owner.IsTextActive() &&
            owner.RuntimeState.ReadField("wMenuDisabled") == 0)
            HandleLinkContact(frame.Player);
    }
    public ScreenTransitionPresentation PrepareForScreenTransition(
        ICollection<RoomEntitySpawn> spawns)
    {
        var presentation = Entity.PrepareForScreenTransition();
        PublishPlacedAlwaysUpdate();
        return presentation;
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(
        Player? player, ICollection<RoomEntitySpawn> spawns)
    {
        if (!Entity.Temporary)
            return PrepareForScreenTransition(spawns);
        if (player is null)
            throw new InvalidOperationException("INTERAC_TIMEPORTAL state zero requires the live Link during preload.");

        // State zero is admitted even during the restricted scroll pass.
        // Perform the real visit, including the menu gate, duplicate scan,
        // packed-position latch and Link overlap, before reporting visibility.
        if (Entity.NativeInitializationPending)
            UpdateFrame(new RoomEntityFrame(player, owner.FrameCounter, false, null), spawns);
        return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    private void DeleteExpiredPortal()
    {
        // interactionDelete happens at this physical visit, before a later
        // handler can allocate the page. Unbind even during outgoing scroll;
        // the scene presenter may outlive the now-reusable allocation.
        ReleaseNativeInteractionSlot();
        owner.RetireEntity(this);
    }

    private void PublishPlacedAlwaysUpdate()
    {
        if (Entity.Temporary || Entity.NativeInitializationPending)
            return;
        // interactionSetAlwaysUpdateBit is part of the $e1 state-zero
        // handler. The scroll dispatcher reads this live physical byte.
        var slot = _slot ?? throw new InvalidOperationException("INTERAC_TIMEPORTAL_SPAWNER has no bound slot.");
        slot[0x40] |= 0x80;
    }
    private void HandleLinkContact(Player player)
    {
        if (player.AcceptsTimePortalContactAt(Entity.GroundZFixed >> 8) && Entity.CheckLinkContact(player.Position, player.NativeLinkCollisionRadii))
        {
            entered(Entity);
            // interactionBeginTimewarp ends in interactionDelete; later
            // slots may allocate this physical page in the same pass.
            owner.RetireEntity(this);
        }
    }
}

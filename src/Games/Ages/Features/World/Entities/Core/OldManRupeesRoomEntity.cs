
namespace Oracles;

internal sealed class OldManRupeesRoomEntity : NpcCharacterRoomEntityAdapter,
    IFixedRoomEntity, IRoomBlocker, ITalkTarget, IOrdinaryNpcEntity,
    INativeInteractionRoomEntity, IScreenTransitionPreloadRoomEntity, INativeObjectGraphicsInitialization
{
    public bool NativeInitializationPending { get; private set; } = true;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => NativeInitializationPending
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(Entity.Record.Id,Entity.Record.SubId) : null;

    internal OldManRupeesRoomEntity(NpcCharacter npc)
        : base(npc, npc.SetTransitionDrawOffset)
    {
        npc.InitializeCollisionRadii(OracleGame.Ages);
        npc.SetScriptButtonSensitive(true);
        npc.ClearNativeVisibility(); // physical state0 owns initial graphic admission.
    }

    public NpcCharacter Npc => Entity;
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending)
        {
            NativeInitializationPending = false;
            Entity.ShowInitializedPresentation();
        }
        // oldManWithRupees.s falls through to the ordinary NPC body.
        Entity.FaceLinkAndAnimateOneUpdate(frame.Player);
    }
    public override ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
        => PrepareForScreenTransition(null,spawns);
    public ScreenTransitionPresentation PrepareForScreenTransition(Player? player, ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending && player is not null)
            UpdateFrame(new RoomEntityFrame(player, 0, false), spawns);
        return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }
    public bool BlocksLink(Vector2 linkCenter) => !NativeInitializationPending && Entity.BlocksLinkCenter(linkCenter);
    public NpcCharacter? FindTalkTarget(Player player) => !NativeInitializationPending && Entity.CanTalkTo(player) ? Entity : null;
}

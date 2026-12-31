
namespace Oracles;

/// <summary>
/// INTERAC_SHOPKEEPER $46:$00 keeps its broad $06/$14 counter collision and
/// script-selected animation instead of using ordinary generic-NPC defaults.
/// </summary>
internal sealed class LynnaShopkeeperRoomEntity
    : NpcCharacterRoomEntityAdapter, IVariableRoomEntity, IFixedRoomEntity,
        IRoomBlocker, ITalkTarget, IOrdinaryNpcEntity, IPlayerRestriction, IUpdatesDuringDialogueRoomEntity,
        INativeObjectGraphicsInitialization, IScreenTransitionPreloadRoomEntity
{
    private bool _initialized;
    internal bool NativeInitialized => _initialized;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => !_initialized
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(InteractionId.Shopkeeper, Entity.Record.SubId) : null;

    public LynnaShopkeeperRoomEntity(
        NpcCharacter npc,
        LynnaShopDatabase database)
        : base(npc, npc.SetTransitionDrawOffset)
    {
        npc.SetDialogue(0, string.Empty, canFace: false, database.TextboxPosition);
        npc.SetScriptButtonSensitive(true);
        npc.SetCollisionRadii(
            database.ShopkeeperRadiusY, database.ShopkeeperRadiusX);
        // shopkeeperState0 retains interactionInitGraphics' imported pose
        // for $01/$02; only the normal shop's $00 overrides it to $03.
        npc.SetScriptAnimation(database.Animation(InteractionId.Shopkeeper,
            npc.Record.SubId == 0 ? 3 : npc.BaseRecord.DefaultAnimation));
        npc.ClearNativeVisibility();
    }

    public NpcCharacter Npc => Entity;
    public bool DisablesSword => false;
    public bool UpdatesDuringDialogue => true;
    public bool DisablesItems => true;
    public bool DisablesRingTransformations => true;

    private bool InitializePresentation()
    {
        if (_initialized) return false;
        _initialized = true;
        Entity.ShowInitializedPresentation();
        return true;
    }

    public override ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        InitializePresentation();
        Entity.SetTerrainEffectsEnabled(true);
        return base.PrepareForScreenTransition(spawns);
    }

    ScreenTransitionPresentation IScreenTransitionPreloadRoomEntity.PrepareForScreenTransition(
        Player? player, ICollection<RoomEntitySpawn> spawns)
    {
        if (!_initialized && player is not null)
        {
            InitializePresentation();
            Entity.PushPlayerAwayAndUpdateDrawPriority(player);
        }
        return PrepareForScreenTransition(spawns);
    }

    public void Update(double delta, Player player)
    {
        if (_initialized) Entity.UpdateNpc(delta, player.Position);
    }

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (InitializePresentation()) Entity.UpdateNpc(FixedUpdateClock.UpdateDelta, frame.Player.Position);
        Entity.PreventPlayerPassing(frame.Player);
        Entity.UpdateDrawPriority(frame.Player, withTerrainEffects: true);
    }

    public bool BlocksLink(Vector2 linkCenter) => Entity.BlocksLinkCenter(linkCenter);

    public NpcCharacter? FindTalkTarget(Player player) =>
        Entity.CanTalkTo(player)
            ? Entity
            : null;
}

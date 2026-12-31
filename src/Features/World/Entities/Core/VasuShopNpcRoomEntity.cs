
namespace Oracles;

/// <summary>
/// Vasu uses asymmetric separation. Snakes reset to their hidden idle frame outside Link's $18 Manhattan
/// radius.
/// </summary>
internal sealed class VasuShopNpcRoomEntity
    : NpcCharacterRoomEntityAdapter, IVariableRoomEntity, IFixedRoomEntity,
        IRoomBlocker, ITalkTarget, IOrdinaryNpcEntity, IPlayerRestriction,
        IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, INativeObjectGraphicsInitialization, INativeInteractionRoomEntity
{
    private readonly VasuShopDatabase _database;
    private readonly VasuShopEvent _script;
    private readonly bool _vasu;
    private readonly bool _snake;
    private readonly string _idleAnimation;
    private bool _initialized;
    private NativeInteractionState? _allocation;
    public bool NativeInitializationPending => !_initialized;
    internal int? NativeEnabled => _allocation?[0x40];

    public void BindNativeInteractionSlot(int slot)
    {
        _allocation = new(_script.RuntimeState, slot);
        _allocation[0x40] = 1;
        _allocation[0x41] = Entity.Record.Id;
        _allocation[0x42] = Entity.Record.SubId;
    }

    public void ReleaseNativeInteractionSlot()
    {
        _allocation?.Clear();
        _allocation = null;
    }

    private void InitializeNativeAllocation()
    {
        if (_initialized) return;
        _initialized = true;
        // vasu.s and ringHelpBook.s state zero publish the native always-update bit.
        // The shared restricted-pass dispatcher reads this byte directly.
        if (_allocation is { } allocation) allocation[0x40] |= 0x80;
        if (Entity.Record is { Id: InteractionId.RingHelpBook, SubId: 1 })
            Entity.SetSourceOamFlags(InteractionGraphicsHeaders.For(AssetRoot)
                .GetInitialOamFlags(InteractionId.RingHelpBook, 1) + 1);
        // Both handlers return through the terrain-effect priority routine.
        Entity.SetTerrainEffectsEnabled(true);
    }

    public VasuShopNpcRoomEntity(
        NpcCharacter npc,
        VasuShopEvent script)
        : base(npc, npc.SetTransitionDrawOffset)
    {
        _script = script;
        var database = _database = script.Database;
        _vasu = npc.Record is { Id: InteractionId.Vasu, SubId: 0x00 };
        _snake = npc.Record.Id == InteractionId.Vasu && npc.Record.SubId != 0;
        // vasu.s ends subid $00 with interactionPushLinkAwayAndUpdateDrawPriority.
        // Snake subids and ringHelpBook.s use only the priority helper; their
        // collision radii serve A-button selection, not Link blocking.
        if (!_vasu) npc.SetBlocksLink(false);
        npc.SetDialogue(0, string.Empty, canFace: false, database.TextboxPosition);
        npc.SetScriptButtonSensitive(true);
        if (_vasu)
        {
            npc.SetCollisionRadii(database.VasuRadiusY, database.VasuRadiusX);
            _idleAnimation = database.Animation(InteractionId.Vasu, 0);
            npc.SetScriptAnimation(_idleAnimation);
        }
        else if (_snake)
        {
            npc.SetCollisionRadii(database.SnakeRadius, database.SnakeRadius);
            _idleAnimation = database.Animation(InteractionId.Vasu, npc.Record.SubId);
            npc.SetScriptAnimation(_idleAnimation);
        }
        else
        {
            npc.SetCollisionRadii(database.SnakeRadius, database.SnakeRadius);
            // interactionInitGraphics leaves both books on the graphics
            // record's default animation $00. Subid $01 changes only palette.
            _idleAnimation = database.Animation(InteractionId.RingHelpBook, 0);
            npc.SetScriptAnimation(_idleAnimation);
        }
    }

    public NpcCharacter Npc => Entity;
    public byte? PendingGraphicsHeader => !_initialized
        ? InteractionGraphicsHeaders.For(Entity.AssetRoot).Get(Entity.Record.Id, Entity.Record.SubId) : null;
    public bool GraphicsOnlyOnRoomArrival => false;
    public bool UpdatesDuringRoomEntityFreeze => true;

    public override ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        InitializeNativeAllocation();
        return base.PrepareForScreenTransition(spawns);
    }
    public bool DisablesSword => false;
    public bool DisablesItems => true;
    public bool DisablesRingTransformations => true;

    public void Update(double delta, Player player) =>
        Entity.UpdateNpc(delta, player.Position);

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns)
    {
        InitializeNativeAllocation();
        _script.UpdateActor(Entity);
        if (_vasu)
        {
            Entity.PreventPlayerPassing(frame.Player);
            Entity.UpdateDrawPriority(frame.Player, withTerrainEffects: true);
            return;
        }

        Entity.UpdateDrawPriority(frame.Player, withTerrainEffects: true);
        if (!_snake || Entity.CurrentScriptAnimationSource != _idleAnimation)
            return;
        Vector2 delta = frame.Player.Position - Entity.Position;
        if (Mathf.Abs(delta.X) + Mathf.Abs(delta.Y) >=
            _database.SnakeProximityRadius)
        {
            // interactionSetAnimation runs on every out-of-range update,
            // pinning the snake to the first (hidden) idle frame.
            Entity.SetScriptAnimation(_idleAnimation);
        }
    }

    public bool BlocksBeforeInteractions => false;

    public bool BlocksLink(Vector2 linkCenter) => _vasu && Entity.BlocksLinkCenter(linkCenter);

    public NpcCharacter? FindTalkTarget(Player player) =>
        Entity.CanScriptTalkTo(
            player,
            _vasu ? _database.VasuRadiusY : _database.SnakeRadius,
            _vasu ? _database.VasuRadiusX : _database.SnakeRadius,
            _database.AButtonPointOffset)
            ? Entity
            : null;
}

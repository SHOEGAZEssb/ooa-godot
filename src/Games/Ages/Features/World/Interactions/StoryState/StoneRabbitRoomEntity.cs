
namespace Oracles;

/// <summary>
/// Native INTERAC_RABBIT $4b:$06 state. These actors have no script or
/// A-button behavior; they only push Link away and update draw priority.
/// </summary>
internal sealed class StoneRabbitRoomEntity
    : NpcCharacterRoomEntityAdapter, IFixedRoomEntity, IRoomBlocker,
        IOrdinaryNpcEntity, IRoomEntityLifetime, INativeObjectGraphicsInitialization,
        IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    private readonly Func<bool> _admit;
    private bool _initialized;
    public bool Finished { get; private set; }
    public bool RefreshStoryState => !_initialized;
    internal override bool ReservesInitializationSlot => !_initialized;
    // rabbitMain.s initializes graphics before evaluating the stone predicate.
    public byte? PendingGraphicsHeader => !_initialized
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(Entity.Record.Id, Entity.Record.SubId) : null;
    public bool UpdatesDuringDialogue => !_initialized;
    public bool UpdatesDuringRoomEntityFreeze => !_initialized;
    public bool BlocksBeforeInteractions => false;

    public NpcCharacter Npc => Entity;

    public StoneRabbitRoomEntity(
        NpcCharacter npc,
        StoneRabbitDatabase database, Func<bool> admit)
        : base(RequireStoneRabbit(npc, database), npc.SetTransitionDrawOffset)
    {
        _admit = admit;
        StoneRabbitRecord state = database.Record;
        Entity.SetBasePalette(state.Palette);
        Entity.SetScriptPaletteOverride(database.StonePalette);
        Entity.SetScriptAnimation(state.Animation);
        Entity.SetCollisionRadii(
            state.CollisionRadius,
            state.CollisionRadius);
        Entity.SetDialogue(0, string.Empty, canFace: false);
        Entity.ClearNativeVisibility();
    }

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns)
    {
        CompleteInitialization();
        if (!Finished) Entity.PushPlayerAwayAndUpdateDrawPriority(frame.Player);
    }

    public override ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        CompleteInitialization();
        return Finished ? ScreenTransitionPresentation.Hidden : base.PrepareForScreenTransition(spawns);
    }

    private void CompleteInitialization()
    {
        if (_initialized) return;
        Entity.SetFlagVisible(_admit());
        _initialized = true;
        if (!Entity.Active)
        {
            Finished = true;
            Entity.NativeActivationChanged?.Invoke(false);
            return;
        }
        Entity.ShowInitializedPresentation();
    }

    public bool BlocksLink(Vector2 linkCenter) =>
        _initialized && !Finished && Entity.BlocksLinkCenter(linkCenter);

    private static NpcCharacter RequireStoneRabbit(
        NpcCharacter npc,
        StoneRabbitDatabase database)
    {
        if (npc.Record.Implementation !=
                NpcImplementationClassification.SpecializedNative ||
            !database.Matches(npc.Record))
        {
            throw new InvalidOperationException(
                $"NPC {npc.Record.Group}:{npc.Record.Room:x2} " +
                $"${npc.Record.Id:x2}:${npc.Record.SubId:x2} cannot use " +
                "the room 1:84 stone-rabbit adapter.");
        }
        return npc;
    }
}

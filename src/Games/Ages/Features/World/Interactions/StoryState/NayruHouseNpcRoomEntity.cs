
namespace Oracles;

internal sealed class NayruHouseNpcRoomEntity
    : NpcRoomEntity, INpcTalkLifecycle
{
    private readonly NayruHouseDatabase _database;
    private readonly OracleRoomData _room;
    private readonly Func<long> _animationTick;

    internal NayruHouseNpcRoomEntity(
        NpcCharacter npc,
        NayruHouseDatabase database,
        OracleRoomData room,
        Func<long> animationTick)
        : base(npc, deleteInactiveScripted: true)
    {
        _database = database;
        _room = room;
        _animationTick = animationTick;
        npc.SetScriptVisible(false);
        OrdinaryInitializationGraphics = InteractionGraphicsHeaders.For(AssetRoot).Get(npc.Record.Id, npc.Record.SubId);
        // impaNpc.s checks progress before graphics; nayru.s and zelda.s
        // load graphics first even when their subid deletes the actor.
        InitializationGraphicsBeforePredicate = npc.Record.Id != AgesInteractionId.ImpaNpc;
        if (!database.Matches(npc.Record))
        {
            throw new InvalidOperationException(
                $"NPC {npc.Record.Group}:{npc.Record.Room:x2} " +
                $"${npc.Record.Id:x2}:${npc.Record.SubId:x2} is not part of " +
                "the imported Nayru-house contract.");
        }
    }

    public NpcCharacter TalkNpc => Entity;
    public override bool BlocksBeforeInteractions => true;
    public override bool BlocksLink(Vector2 linkCenter) => Initialized && base.BlocksLink(linkCenter);
    public override NpcCharacter? FindTalkTarget(Player player) => Initialized ? base.FindTalkTarget(player) : null;

    protected override void BeforeInitializationPredicate(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.Record.Id != AgesInteractionId.ImpaNpc) return;
        // The layout write is unconditional, even when getImpaNpcState rejects
        // this placed interaction. It does not rebuild collisions or tiles.
        NayruHouseRecord record = _database.Record;
        _room.SetLayoutTileOnly(PackedCenter(record.StairPosition), (byte)record.StairTile, _animationTick());
    }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.Record.Id == AgesInteractionId.ImpaNpc)
            Entity.SetExplicitDrawPriority(ObjectDrawPriority.BehindLinkZIndex, withTerrainEffects: true);
        Entity.SetScriptVisible(true);
        if (Entity.Record is { Id: AgesInteractionId.ImpaNpc, Var03: 0x01 or 0x0a })
            Entity.SetFacingDirection(Vector2I.Up);
        return false;
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.Record.Id == AgesInteractionId.ImpaNpc)
        {
            if (Entity.Record.Var03 is 0x01 or 0x0a)
                Entity.AnimateAsNpcOneUpdate(frame.Player);
            else
                Entity.FaceLinkImmediatelyAndAnimateAsNpcOneUpdate(frame.Player);
        }
        else Entity.FaceLinkAndAnimateOneUpdate(frame.Player);
        return true;
    }

    public void OnNpcTalkStarted()
    {
    }

    public void OnNpcTalkEnded()
    {
        if (Entity.Record is { Id: AgesInteractionId.ImpaNpc, Var03: 0x01 or 0x0a })
            Entity.SetFacingDirection(Vector2I.Up);
    }

    private static Vector2 PackedCenter(int packed) => new(
        (packed & 0x0f) * OracleRoomData.MetatileSize +
            OracleRoomData.MetatileSize / 2,
        (packed >> 4) * OracleRoomData.MetatileSize +
            OracleRoomData.MetatileSize / 2);
}

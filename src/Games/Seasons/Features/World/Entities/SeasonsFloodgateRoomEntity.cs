namespace Oracles;

// miscellaneous1.s, INTERAC $6b. Each placement owns its native state and script.
internal sealed class SeasonsFloodgateRoomEntity : NativeNpcRoomEntity
{
    private readonly SeasonsGameplaySession session;
    private readonly SeasonsTalkNpcDatabase data;
    private readonly NativeObjectInstruction source;
    private readonly OracleRoomData room;

    internal SeasonsFloodgateRoomEntity(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room) : base(
            source.SubId == Key ? NpcCharacter.CreateLogicOnly(room, source) :
                data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    {
        this.session = session;
        this.data = data;
        this.source = source;
        this.room = room;
        // $6b:$00 and $01 call interactionInitGraphics, but $04 is a
        // script-only treasure controller with no sprite or animation clock.
        InitializationGraphics = () => source.SubId == Keeper ||
            source.SubId == Drain && !session.Save.HasRoomFlag(room.Group, room.Id, PoolDrained)
            ? InteractionGraphicsHeaders.For(room.AssetRoot).Get(source.Id, source.SubId) : null;
        InitializationGraphicsOnlyOnRoomArrival = false;
    }

    internal const int Keeper = 0, Drain = 1, Key = 4;
    internal const byte PoolDrained = OracleSaveData.RoomFlag40;

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        Npc.SetBlocksLink(false);
        switch (source.SubId)
        {
            case Keeper:
                session.Memory.SetWramByte(0xcfc1, 0);
                Npc.SetFixedDrawPriority(ObjectDrawPriority.BehindLinkZIndex);
                Npc.SetScriptVisible(true);
                StartScript();
                return true;
            case Drain:
                if (session.Save.HasRoomFlag(room.Group, room.Id, PoolDrained))
                {
                    int tile = DungeonSwitchDatabase.For(room.AssetRoot).SwitchOnTile;
                    room.SetPositionTileAndCollision(new(0x88, 0x68), (byte)tile, null, (long)session.AnimationTicks);
                    Delete();
                    return false;
                }
                session.Memory.SetField("wSwitchState", 0);
                Npc.SetFixedDrawPriority(ObjectDrawPriority.FixedLowPriorityZIndex);
                StartScript();
                return false;
            case Key:
                int flags = session.Save.GetRoomFlags(room.Group, room.Id);
                if ((flags & (PoolDrained | OracleSaveData.RoomFlagItem)) != PoolDrained)
                    WriteByte(0x44, 0); // keep polling in state zero until the pool drains.
                else
                {
                    var key = session.Entities.Treasures.GetObject(SeasonsTreasureId.FloodgateKey, 0);
                    session.Entities.TryCreateGroundTreasure(GroundTreasureGrantRequest.FromPlacedObject(room, source, key));
                }
                return false;
            default: throw new NotSupportedException($"{source.Source}: floodgate subid ${source.SubId:x2}.");
        }
    }

    private SeasonsFloodgateScriptHost StartScript()
    {
        var host = new SeasonsFloodgateScriptHost(this, session, data, room, data.Program(source.Id, source.SubId, 0));
        Script = host;
        return host;
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (source.SubId != Key)
        {
            Npc.AdvanceAnimationUpdates(1);
            if (source.SubId == Keeper) Npc.PreventPlayerPassing(frame.Player);
            return false;
        }
        if (ReadByte(0x44) != 1) return false;
        if (session.Save.HasTreasure(SeasonsTreasureId.FloodgateKey))
        {
            WriteByte(0x44, 2);
            StartScript().BeginKeyReaction();
        }
        return true;
    }

    protected override void AdvanceNpc(RoomEntityFrame frame) { }
}

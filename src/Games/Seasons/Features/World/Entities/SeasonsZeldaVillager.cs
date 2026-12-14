using static Oracles.SeasonsInteractionId;

namespace Oracles;

internal sealed class SeasonsZeldaVillager : NativeNpcRoomEntity
{
    private const int RestingAnimation = 0x7b;
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;

    internal SeasonsZeldaVillager(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        OracleRoomData room, NativeObjectInstruction source)
        : base(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    {
        _session = session;
        _data = data;
    }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        var actor = Npc.Record;
        if (actor.Id == Impa && (_session.Save.HasGlobalFlag(SeasonsGlobalFlag.FinishedGame) ||
            !SeasonsZeldaVillagersRoom.VillagersSeenBeforeSeed(_session)))
        {
            Delete();
            return false;
        }
        Npc.SetScriptVisible(true);
        Npc.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(actor.Id is Zelda or Impa ? 0x82 : 0x81));
        int? resting = (actor.Id, actor.SubId) switch
        {
            (Zelda, 7) => null,
            (Impa, 2) => ObjectDirection.Left,
            (ZeldaVillagerBd, 1) => ObjectDirection.Right,
            (ZeldaVillagerBc or ZeldaVillagerBe, 1) => null,
            (ZeldaVillagerBc or ZeldaVillagerBd or ZeldaVillagerBe, 2) => ObjectDirection.Down,
            _ => throw new NotSupportedException($"zeldaVillagersRoom.s: unexpected ${actor.Id:x2}:${actor.SubId:x2}.")
        };
        if (resting.HasValue)
        {
            WriteByte(RestingAnimation, resting.Value);
            SetAnimation(resting.Value);
        }
        Script = new SeasonsTalkNpcScriptHost(this, _session, _data, _data.Program(actor.Id, actor.SubId, 0));
        return actor.Id != Impa; // impa.s returns immediately after interactionSetScript.
    }

    protected override void AdvanceNpc(RoomEntityFrame frame)
    {
        if (Npc.Record.Id == Zelda) Npc.FaceLinkAndAnimateOneUpdate(frame.Player);
        else Npc.AnimateAsNpcOneUpdate(frame.Player);
    }
}

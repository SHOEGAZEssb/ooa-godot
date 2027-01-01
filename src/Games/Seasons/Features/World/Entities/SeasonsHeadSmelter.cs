namespace Oracles;

// headSmelter.s shares the talk and scripted movement states between both placements.
internal sealed class SeasonsHeadSmelter : NativeNpcRoomEntity
{
    internal const int Temple = 0, Furnace = 1;
    internal const int AssistantMove = 4, AssistantDance = 5;
    private const int State = 0x44, Substate = 0x45, DanceTimer = 0x43, XHigh = 0x4d;
    private const int Talk = 1, MoveScript = 2, Dance = 3;
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;
    internal SeasonsHeadSmelter(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room)
        : base(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    {
        _session = session;
        _data = data;
        InitializationGraphics = () => Present ? InteractionGraphicsHeaders.For(AssetRoot).Get(source.Id, source.SubId) : null;
    }

    private bool Present => Npc.Record.SubId == Furnace
        ? _session.Save.HasGlobalFlag(SeasonsGlobalFlag.UnblockedAutumnTemple)
        : !_session.Save.HasRoomFlag(Npc.Record.Group, Npc.Record.Room, OracleSaveData.RoomFlag80);

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!Present) { Delete(); return false; }
        Npc.SetScriptVisible(true);
        Npc.SetExplicitDrawPriority(ObjectDrawPriority.BehindLinkZIndex);
        Script = new SeasonsSmelterScriptHost(this, _session, _data,
            Npc.Record.SubId == Furnace ? "headSmelterAtFurnaceScript" : "headSmelterAtTempleScript");
        return false;
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        int state = ReadByte(State);
        if (state == Talk)
        {
            Npc.SetBlocksLink(true);
            return false;
        }
        Npc.SetBlocksLink(false);
        if (state == MoveScript) Npc.AdvanceAnimationUpdates(1);
        else if (state == Dance) _session.Memory.SetField("wTmpcfc0", 0);
        else throw new InvalidOperationException($"Head Smelter $53:${Npc.Record.SubId:x2} state ${state:x2}.");
        Script!.AdvanceObjectUpdate(frame.Player);
        if (state == Dance) AdvanceDance(this, _session.Memory, leader: true);
        return true;
    }

    protected override void AdvanceNpc(RoomEntityFrame frame)
    {
        // state 1 calls objectPreventLinkFromPassing once before npcFaceLinkAndAnimate's own push.
        Npc.PreventPlayerPassing(frame.Player);
        Npc.FaceLinkAndAnimateOneUpdate(frame.Player);
    }

    // headSmelter.s state 3 publishes one pulse before subrosian.s state 5 visits each later slot.
    internal static void AdvanceDance(NativeNpcRoomEntity actor, OracleRuntimeState memory, bool leader)
    {
        const int firstAnimation = 4, finishBit = 3, stepUpdates = 8, idle = 1;
        int phase = actor.ReadByte(Substate);
        if (leader || phase != 0) actor.Npc.AdvanceAnimationUpdates(1);
        if (phase > idle)
        {
            int delta = actor.Npc.ConsumeAnimationParameter();
            if (delta != 0) actor.WriteByte(XHigh, (actor.ReadByte(XHigh) + delta) & 0xff);
            if (leader)
            {
                actor.WriteByte(DanceTimer, actor.ReadByte(DanceTimer) - 1);
                if (actor.ReadByte(DanceTimer) == 0) actor.WriteByte(Substate, idle);
                return;
            }
        }
        int pulse = memory.ReadField("wTmpcfc0");
        if (pulse == 0) return;
        int bit = System.Numerics.BitOperations.Log2((uint)pulse);
        if (bit == finishBit)
        {
            if (!leader) actor.WriteByte(Substate, 0);
            actor.WriteByte(State, leader ? Talk : AssistantMove);
            return;
        }
        actor.WriteByte(Substate, bit + 1);
        if (leader) actor.WriteByte(DanceTimer, stepUpdates);
        actor.SetAnimation(firstAnimation + bit);
    }
}

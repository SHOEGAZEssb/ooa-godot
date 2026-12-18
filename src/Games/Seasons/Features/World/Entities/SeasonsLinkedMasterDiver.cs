namespace Oracles;

// linkedMasterDiver.s: $cd:$00 in the house. The cave controllers have separate state machines.
internal sealed class SeasonsLinkedMasterDiver : NativeNpcRoomEntity
{
    private enum Conversation { Beginning, Begun, ChallengeReturn, Done }
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;

    internal SeasonsLinkedMasterDiver(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room)
        : base(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    {
        _session = session;
        _data = data;
    }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!_data.ShouldShow(Npc.Record, _session.Save, _session.Memory))
        {
            Delete();
            return false;
        }

        const int textPage = 0x73, diverPage = 0x4c, signalCount = 3;
        WriteByte(textPage, diverPage);
        var commands = _data.Program(Npc.Record.Id, Npc.Record.SubId, (int)SelectConversation(_session.Save));
        Script = new SeasonsUpgradeSecretScriptHost(this, _session, _data, commands);
        for (int i = 0; i < signalCount; i++) _session.Signal(i, 0);
        SetAnimation(ObjectDirection.Down);
        Npc.SetScriptVisible(true);
        Npc.AnimateAsNpcOneUpdate(frame.Player);
        return false; // state 1 first runs the script on the next visit.
    }

    private static Conversation SelectConversation(OracleSaveData save)
    {
        const int challengeGroup = 7, finishRoom = 0xea;
        if (save.HasGlobalFlag(SeasonsGlobalFlag.DoneDiverSecret)) return Conversation.Done;
        if (save.HasRoomFlag(challengeGroup, finishRoom, OracleSaveData.RoomFlag40))
        {
            save.SetRoomFlag(challengeGroup, finishRoom, OracleSaveData.RoomFlag40, false);
            return Conversation.ChallengeReturn;
        }
        return save.HasGlobalFlag(SeasonsGlobalFlag.BeganDiverSecret) ? Conversation.Begun : Conversation.Beginning;
    }

    protected override void AdvanceNpc(RoomEntityFrame frame)
    {
        const int animationDisabled = 0x7f;
        if (ReadByte(animationDisabled) == 0) base.AdvanceNpc(frame);
    }
}

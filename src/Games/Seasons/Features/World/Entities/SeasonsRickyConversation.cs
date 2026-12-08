namespace Oracles;

// companionScripts.s: the North Horon glove exchange ($03) and temporary Ricky's farewell ($00).
internal sealed class SeasonsRickyConversation : NativeNpcRoomEntity
{
    internal const int TalkedBefore = 0x10, HasLeft = 0x40, GlovesReturned = 0x80;
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;

    internal SeasonsRickyConversation(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room)
        : base(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    {
        _session = session;
        _data = data;
        Npc.SetBlocksLink(false);
    }

    public override bool UpdatesDuringDialogue => NativeInitializationPending || (ReadByte(0x40) & 0x80) != 0;
    public override bool UpdatesDuringRoomEntityFreeze => UpdatesDuringDialogue;

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (DeleteOnDeath()) return false;
        if (Npc.Record.SubId == 0)
        {
            var memory = _session.Memory;
            if ((memory.ReadField("wLinkObjectIndex") & 1) == 0 || memory.ReadWramByte(0xd101) != SpecialObjectId.Ricky ||
                _session.Inventory.AnimalCompanion == SpecialObjectId.Ricky)
            {
                Delete();
                return false;
            }
            memory.SpecialObjectSlotState = AnimalCompanionState.Scripted;
            memory.SetWramByte(0xd103, 2);
            memory.SetWramByte(0xd13f, memory.ReadWramByte(0xd130));
            Script = new SeasonsRickyScriptHost(this, _session, _data);
            return false;
        }
        if ((_session.Save.ReadField("wRickyState") & GlovesReturned) != 0) { Delete(); return false; }
        WriteByte(0x79, SpecialObjectId.Ricky);
        WriteByte(0x40, 0x81);
        Script = new SeasonsRickyScriptHost(this, _session, _data);
        return false;
    }

    private bool DeleteOnDeath()
    {
        if (_session.Memory.ReadField("wLinkDeathTrigger") == 0) return false;
        _session.Memory.SetField("wDisabledObjects", 0);
        Delete();
        return true;
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (DeleteOnDeath()) return true;
        switch (ReadByte(0x44))
        {
            case 2:
                _session.Inventory.LoseTreasure(TreasureId.RickyGloves);
                _session.Memory.SetField("wMenuDisabled", 1);
                WriteByte(0x44, 3);
                _session.Save.WriteField("wRickyState", (byte)(_session.Save.ReadField("wRickyState") | GlovesReturned));
                if (_session.Inventory.AnimalCompanion != SpecialObjectId.Ricky) return true;

                _session.Save.WriteField("wFluteIcon", 1);
                _session.Inventory.GiveTreasure(TreasureId.Flute, SpecialObjectId.Ricky);
                _session.Sound.PlaySound(_session.Entities.Treasures.GetBehaviour(TreasureId.Flute).Sound);
                _session.Memory.SetField("wStatusBarNeedsRefresh", (byte)(_session.Memory.ReadField("wStatusBarNeedsRefresh") | 1));
                WriteByte(0x5c, 3);
                frame.Player.RequestGetItemState(1);
                Npc.SetStatePosition(frame.Player.Position + new Vector2(0, -14));
                WriteByte(0x5a, 0x80);
                Npc.SetFixedDrawPriority(ObjectDrawPriority.FixedHighPriorityZIndex);
                Npc.SetScriptVisible(true);
                break;
            case 3:
                if (_session.Entities.TextActiveSource()) return true;
                WriteByte(0x5a, ReadByte(0x5a) & 0x7f);
                Npc.SetScriptVisible(false);
                Script!.SetDisabledObjects((_session.Memory.ReadField("wLinkObjectIndex") & 15) << 5);
                break;
        }
        return false;
    }

    protected override void AdvanceNpc(RoomEntityFrame frame) { }
}

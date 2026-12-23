namespace Oracles;

// sunkenCityBullies.s: the three slots synchronize through wDimitriState.
internal sealed class SeasonsSunkenCityBully : NativeNpcRoomEntity, IAlwaysUpdateDuringScreenTransitionRoomEntity
{
    private const int Waiting = 1, Leaving = 2, AfterDeparture = 3;
    private const int Leader = 0, LastToLeave = 1;
    private const int Airborne = 0x77, HasBombs = 0x78, TakeBombs = 0x79;
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;

    internal SeasonsSunkenCityBully(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room)
        : base(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    { _session = session; _data = data; }

    public override bool UpdatesDuringDialogue => !NativeInitializationPending;
    public override bool UpdatesDuringRoomEntityFreeze => UpdatesDuringDialogue;
    public void UpdateDuringScreenTransition(RoomEntityFrame frame)
    {
        if (!Finished && !NativeInitializationPending) UpdateFrame(frame, []);
    }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        int flags = _session.Save.ReadField("wDimitriState");
        bool departed = (flags & SeasonsCompanionInteraction.HasLeft) != 0;
        if (_session.Save.HasFinishedGame || !departed &&
            (_session.Memory.ReadWramByte(0xd101) != SpecialObjectId.Dimitri ||
             _session.Inventory.AnimalCompanion == SpecialObjectId.Dimitri ||
             (flags & (SeasonsCompanionInteraction.RestHouseVisited | SeasonsCompanionInteraction.PatrolStarted)) !=
                SeasonsCompanionInteraction.RestHouseVisited))
        {
            Delete();
            return false;
        }

        const int textGroup = 0x21, instrumentLockUpdates = 0x78;
        int state = departed ? AfterDeparture : Waiting;
        WriteByte(0x44, state);
        WriteByte(0x40, ReadByte(0x40) | 0x80);
        Npc.SetScriptVisible(true);
        Npc.AnimateAsNpcOneUpdate(frame.Player);
        WriteByte(0x50, ObjectSpeed.Speed140);
        SetHighTextIndex(textGroup);
        var positions = _data.NativeTable(departed ? "bullies-after" : "bullies-before");
        int subId = Npc.Record.SubId;
        Npc.SetStatePosition(new(positions[2 * subId + 1], positions[2 * subId]));
        Script = new BullyScript(this, _session, _data, state);
        if (departed) SetAnimation(_data.NativeTable("bullies-poses")[subId]);
        else
        {
            if (subId == Leader) CheckBombs();
            frame.Player.DisableInstruments(instrumentLockUpdates);
        }
        return false;
    }

    private void CheckBombs()
    {
        WriteByte(HasBombs, _session.Inventory.Bombs == 0 ? 0 : 1);
        // writeobjectbyte yields. func_743e collects payment before TX_2112 on the next visit.
        if (ReadByte(TakeBombs) == 0) return;
        WriteByte(TakeBombs, 0);
        _session.Save.WriteField("wNumBombs", 0);
        var memory = _session.Memory;
        memory.SetField("wStatusBarNeedsRefresh", (byte)(memory.ReadField("wStatusBarNeedsRefresh") | 2));
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        const int scrolling = 0x0e, gravity = 0x40;
        var memory = _session.Memory;
        if (ReadByte(0x44) == Leaving)
        {
            WriteByte(Airborne, AdvanceScriptedJump(gravity) ? 0 : 1);
            Npc.AnimateAndUpdateDrawPriorityOneUpdate(frame.Player);
            return false;
        }
        if ((memory.ReadField("wScrollMode") & scrolling) != 0) return true;
        // the airborne $c0 priority lasts only until interactionAnimateAsNpc runs again.
        Npc.ClearFixedDrawPriority();
        Npc.AnimateAsNpcOneUpdate(frame.Player);
        if (ReadByte(0x44) == Waiting)
        {
            if (Npc.Record.SubId == Leader) CheckBombs();
            if ((_session.Save.ReadField("wDimitriState") & SeasonsCompanionInteraction.BombsGiven) != 0)
            {
                WriteByte(0x44, Leaving);
                Npc.SetBlocksLink(false);
                ((BullyScript)Script!).StartPatrol();
                return true;
            }
        }
        if (memory.ReadField("wPaletteThread_mode") != 0 || _session.Transitions.NativePaletteFadeActive) return true;
        bool landed = AdvanceScriptedJump(gravity);
        if (!landed) Npc.SetFixedDrawPriority(ObjectDrawPriority.FixedHighPriorityZIndex, withTerrainEffects: true);
        WriteByte(Airborne, landed ? 0 : 1);
        return false;
    }

    protected override void AdvanceNpc(RoomEntityFrame frame)
    {
        // state 2 tests the wrapped Y high byte after applyspeed.
        if (ReadByte(0x44) != Leaving || (ReadByte(0x4b) & 0x80) == 0) return;
        // the first two exits leave the menu and object masks for subid $01 to clear.
        ((BullyScript)Script!).LeavePatrol();
        if (Npc.Record.SubId == LastToLeave)
        {
            if (_session.Dialogue.IsOpen) _session.Dialogue.Close();
            _session.Memory.SetField("wDisabledObjects", 0);
            _session.Memory.SetField("wMenuDisabled", 0);
        }
        Delete();
    }

    private sealed class BullyScript(SeasonsSunkenCityBully actor, SeasonsGameplaySession session,
        SeasonsTalkNpcDatabase data, int state) : SeasonsTalkNpcScriptHost(actor, session, data,
            data.Program(actor.Npc.Record.Id, actor.Npc.Record.SubId, state))
    {
        internal void StartPatrol() => ReplaceObjectScript(NpcData.Program(Owner.Npc.Record.Id, Owner.Npc.Record.SubId, Leaving));
        internal void LeavePatrol() => RelinquishInputControl();

        // the leader's script ends before the native state switch. Only state 2 deletes the actor.
        public override void ScriptEnded() { }
    }
}

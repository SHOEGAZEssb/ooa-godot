namespace Oracles;

// zeldaKidnappedRoom.s keeps state zero through both allocation and scroll-in.
internal sealed class SeasonsZeldaRescueRoom : NativeNpcRoomEntity
{
    private const int Substate = 0x45, RowSize = 5;
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;
    private readonly OracleRoomData _room;
    private readonly NativeObjectInstruction _source;

    internal SeasonsZeldaRescueRoom(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        OracleRoomData room, NativeObjectInstruction source)
        : base(data.CreateUninitializedActor(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    {
        _session = session;
        _data = data;
        _room = room;
        _source = source;
        Npc.SetScriptVisible(false);
        Npc.SetBlocksLink(false);
    }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (ReadByte(Substate) == 0)
        {
            if (!_session.Save.HasGlobalFlag(SeasonsGlobalFlag.ImpaAskedToSaveZelda) ||
                _session.Save.HasGlobalFlag(SeasonsGlobalFlag.ZeldaSavedFromVire))
            {
                Delete();
                return false;
            }
            Spawn("rescue-king");
            Spawn("rescue-zelda");
            Spawn("rescue-moblins");
            WriteByte(Substate, 1);
            Initialized = false;
            return false;
        }
        if ((_session.Memory.ReadField("wScrollMode") & 1) == 0)
        {
            Initialized = false;
            return false;
        }
        Script = new RescueScript(this, _session, _data);
        return true;
    }

    protected override void AdvanceNpc(RoomEntityFrame frame) { }

    private void Spawn(string table)
    {
        var rows = _data.NativeTable(table);
        for (int i = 0; i < rows.Length; i += RowSize)
        {
            var child = _source with { Id = rows[i], SubId = rows[i+1], Var03 = rows[i+2], Y = rows[i+3], X = rows[i+4] };
            if (_session.Entities.TryAllocateInteraction(() => new SeasonsZeldaRescueActor(_session, _data, _room, child)) == null)
                break;
        }
    }

    public override void ReleaseNativeInteractionSlot()
    {
        _session.Link.CancelZeldaRescueWalk(this);
        _session.Link.EndCutsceneControl(this);
        base.ReleaseNativeInteractionSlot();
    }

    private sealed class RescueScript(SeasonsZeldaRescueRoom controller, SeasonsGameplaySession session, SeasonsTalkNpcDatabase data)
        : SeasonsTalkNpcScriptHost(controller, session, data, data.Program("ZeldaBeingKidnappedScript"))
    {
        // $c3 jumps straight to interactionRunScript and ignores its carry return.
        public override void ScriptEnded() { }

        public override bool GateOpen(string gate) => gate == "NoEnemies" ? Entities.RoomEnemyCount == 0 : base.GateOpen(gate);

        public override int ReadMemory(string binding) => binding == "$d001"
            ? Session.Memory.ReadWramByte(0xd001) : base.ReadMemory(binding);

        public override void WriteMemory(string binding, int value)
        {
            switch (binding)
            {
                case "$ccab": InputControl.SetScreenTransitionsDisabled(checked((byte)value)); return;
                case "$cfc0": Session.Memory.SetWramByte(0xcfc0, checked((byte)value)); return;
                default: base.WriteMemory(binding, value); return;
            }
        }

        public override void RunNativeHandler(string handler)
        {
            switch (handler)
            {
                case "asm15 restartSound": Session.Sound.RestartNativeSound(); return;
                case "asm15 scriptHelp.zeldaKidnappedRoom_loadImpa": controller.Spawn("rescue-impa"); return;
                case "asm15 scriptHelp.playLinkCutscene2":
                    Session.Link.RequestZeldaRescueWalk(controller, NpcData.NativeTable("rescue-destination"),
                        NpcData.NativeTable("rescue-directions"),
                        System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(NpcData.NativeTable("rescue-link-animation")));
                    return;
                case "asm15 scriptHelp.forceLinkState8AndSetDirection, DIR_UP":
                    Session.Link.RequestNativeScriptFacing(Owner, ObjectDirection.Up); return;
                case "asm15 scriptHelp.forceLinkState8AndSetDirection, DIR_LEFT":
                    Session.Link.RequestNativeScriptFacing(Owner, ObjectDirection.Left); return;
                case "asm15 scriptHelp.forceLinkState8AndSetDirection, DIR_DOWN":
                    Session.Link.RequestNativeScriptFacing(Owner, ObjectDirection.Down); return;
                case "asm15 scriptHelp.linkedScript_giveRing, BLUE_JOY_RING":
                    SeasonsRingReward.Spawn(Session, (int)RingId.BlueJoy, handler); return;
                default: base.RunNativeHandler(handler); return;
            }
        }
    }
}

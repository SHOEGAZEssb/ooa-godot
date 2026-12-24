namespace Oracles;

// companionScripts.s: North Horon, Sunken City and Mt. Cucco.
internal sealed class SeasonsCompanionInteraction : NativeNpcRoomEntity
{
    internal const int RickyFarewell = 0, SunkenCityEntrance = 2, RickyGloves = 3, DimitriRescue = 5,
        MtCuccoMoosh = 6, MoblinRestHouse = 7, DimitriBoundary = 8, NorthHoronEntry = 9;
    internal const int FedMoosh = 0x80;
    private const int HasBanana = 0x78, TossStarted = 0x7a;
    private const int RunningScript = 1, TossingBanana = 2;
    internal const int BombsGiven = 0x08, PatrolStarted = 0x10, RestHouseVisited = 0x20, DimitriTutorial = 0x80;
    internal const int TalkedBefore = 0x10, NorthHoronVisited = 0x20, HasLeft = 0x40, GlovesReturned = 0x80;
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;

    internal SeasonsCompanionInteraction(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room)
        : base(source.SubId is RickyFarewell or SunkenCityEntrance or DimitriRescue or MoblinRestHouse or DimitriBoundary or NorthHoronEntry
            ? NpcCharacter.CreateLogicOnly(room, source)
            : data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    {
        _session = session;
        _data = data;
        Npc.SetBlocksLink(false);
        if (source.SubId is RickyGloves or MtCuccoMoosh)
            Npc.DeferNativeGraphics();
    }

    public override bool UpdatesDuringDialogue => NativeInitializationPending || (ReadByte(0x40) & 0x80) != 0;
    public override bool UpdatesDuringRoomEntityFreeze => UpdatesDuringDialogue;

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (DeleteOnDeath()) return false;
        if (Npc.Record.SubId == NorthHoronEntry)
        {
            if (!_session.Save.IsLinkedGame && !_session.Save.HasTreasure(TreasureId.Flute))
                _session.Inventory.AssignAnimalCompanion(SpecialObjectId.Ricky);
            _session.Save.WriteField("wRickyState", (byte)(_session.Save.ReadField("wRickyState") | NorthHoronVisited));
            Delete();
            return false;
        }
        if (Npc.Record.SubId == MtCuccoMoosh)
        {
            if ((_session.Save.ReadField("wMooshState") & FedMoosh) != 0) Delete();
            else
            {
                // $71:$06 samples the treasure only on entry, even on the repeat dialogue path.
                Npc.SetStatePosition(new(0x2c, 0x1c));
                WriteByte(HasBanana, _session.Save.HasTreasure(TreasureId.SpringBanana) ? 1 : 0);
                Script = new SeasonsCompanionScriptHost(this, _session, _data);
            }
            return false;
        }
        if (Npc.Record.SubId == MoblinRestHouse)
        {
            _session.Save.WriteField("wDimitriState", (byte)(_session.Save.ReadField("wDimitriState") | RestHouseVisited));
            Delete();
            return false;
        }
        if (Npc.Record.SubId == DimitriRescue)
        {
            if ((_session.Save.ReadField("wDimitriState") & DimitriTutorial) != 0 ||
                _session.Inventory.AnimalCompanion == SpecialObjectId.Dimitri) Delete();
            else Script = new SeasonsCompanionScriptHost(this, _session, _data);
            return false;
        }
        if (Npc.Record.SubId == SunkenCityEntrance)
        {
            var memory = _session.Memory;
            int animal = memory.ReadWramByte(0xd101);
            if ((memory.ReadField("wLinkObjectIndex") & 1) == 0 || animal is not (SpecialObjectId.Ricky or SpecialObjectId.Moosh))
            {
                Delete();
                return false;
            }
            memory.SpecialObjectSlotState = AnimalCompanionState.Scripted;
            if (animal == SpecialObjectId.Ricky)
            {
                memory.SetWramByte(0xd103, SeasonsSunkenCityDeparture.StartRicky);
                Delete();
                return false;
            }
            memory.SetWramByte(0xd103, SeasonsSunkenCityDeparture.WaitForScript);
            memory.SetWramByte(0xd13f, SeasonsSunkenCityDeparture.MooshFacingRight);
            Script = new SeasonsCompanionScriptHost(this, _session, _data);
            return false;
        }
        if (Npc.Record.SubId == DimitriBoundary)
        {
            // admission is sampled once. The first boundary check falls through on this visit.
            if (_session.Memory.ReadWramByte(0xd101) != SpecialObjectId.Dimitri ||
                _session.Inventory.AnimalCompanion == SpecialObjectId.Dimitri) Delete();
            return !Finished;
        }
        if (Npc.Record.SubId == RickyFarewell)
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
            Script = new SeasonsCompanionScriptHost(this, _session, _data);
            return false;
        }
        if ((_session.Save.ReadField("wRickyState") & GlovesReturned) != 0) { Delete(); return false; }
        WriteByte(0x79, SpecialObjectId.Ricky);
        WriteByte(0x40, 0x81);
        Script = new SeasonsCompanionScriptHost(this, _session, _data);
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
        if (Npc.Record.SubId == MtCuccoMoosh)
        {
            if (ReadByte(0x44) == TossingBanana)
            {
                TossBanana();
                return true;
            }
            var memory = _session.Memory;
            if (CompanionRuntimeState.ReadScriptButton(memory) != 0 && ReadByte(HasBanana) != 0 && ReadByte(TossStarted) == 0)
            {
                WriteByte(TossStarted, 1);
                memory.SetField("wMenuDisabled", 1);
                Npc.SetStatePosition(frame.Player.Position);
                WriteByte(0x4f, frame.Player.ObjectZHigh);
                WriteByte(0x49, OracleObjectMovement.Shared.RelativeAngle(Npc.Position, CompanionRuntimeState.Read(memory).Position));
                const byte down = 2, faceDownAnimation = 3;
                memory.SetWramByte(0xd108, down);
                memory.SetWramByte(0xd13f, faceDownAnimation);
            }
            return false;
        }
        if (Npc.Record.SubId == DimitriBoundary)
        {
            const int scrolling = 0x0e, westEdgeX = 0x10, topY = 0x30, bottomY = 0x50, warning = 0x211e;
            var memory = _session.Memory;
            if ((memory.ReadField("wScrollMode") & scrolling) != 0 ||
                memory.ReadWramByte(0xd10b) is < topY or >= bottomY || memory.ReadWramByte(0xd10d) >= westEdgeX)
                return true;
            _session.Entities.Entities<DimitriCompanionRoomEntity>().Single().StopAtWestExit(frame.Player, westEdgeX);
            _session.ShowText(warning, _data.Text(warning));
            return true;
        }
        if (Npc.Record.SubId != RickyGloves) return false;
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
                Npc.InitializeDeferredGraphics();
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

    private void TossBanana()
    {
        const int visible = 0x80, initialSpeedZ = -0x140, gravity = 0x40, groundedUpdates = 0x10;
        if ((ReadByte(0x5a) & visible) == 0)
        {
            WriteByte(0x50, ObjectSpeed.Speed140);
            SetSpeedZ(initialSpeedZ);
            WriteByte(0x5a, visible);
            Npc.InitializeDeferredGraphics();
            Npc.SetFixedDrawPriority(ObjectDrawPriority.FixedHighPriorityZIndex);
            Npc.SetScriptVisible(true);
            WriteByte(0x46, groundedUpdates);
        }
        if (_session.Entities.TextActiveSource()) return;
        if (!AdvanceScriptedJump(gravity))
        {
            Move(ReadByte(0x50), ReadByte(0x49));
            return;
        }
        // the landing update counts toward the wait. The script resumes on the next visit.
        WriteByte(0x46, ReadByte(0x46) - 1);
        if (ReadByte(0x46) != 0) return;
        WriteByte(0x44, RunningScript);
        _session.Inventory.LoseTreasure(TreasureId.SpringBanana);
        WriteByte(0x5a, ReadByte(0x5a) & ~visible);
        Npc.SetScriptVisible(false);
    }

    protected override void AdvanceNpc(RoomEntityFrame frame) { }
}

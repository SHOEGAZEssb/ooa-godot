
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidatePalaceRescueRom()
    {
        foreach (bool batch in new[] { false, true })
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(5,0xce);
            _inventory.EquipA(0); _inventory.EquipB(0);
            _entities.RuntimeState.SetWramByte(AgesWramAddress.wDisabledObjects,1);
            _entities.RuntimeState.SetWramByte(AgesWramAddress.wMenuDisabled,1);
            _roomEvents.Get<PalacePossessionEvent>().CompleteFight(new PalacePossessionDatabase());
            FailIf(!_roomEvents.Get<PalacePossessionEvent>().HasState || _player.Position!=Vector2.Zero ||
                _entities.EntityAdapters<PalacePossessionRoomEntity>().Count()!=1 || _entities.RoomEnemyCount!=0,
                "veranPossessionBoss_nayru_state14 must retire the fight and hand off to one Palace rescue interaction $6e:$00.");
            var rom=new SomariaRom(_saveData,_random.CaptureState(),_currentRoom,0,0,0)
                {CompanionDispatchEnabled=true,HostileEnemiesEnabled=true,HostilePartsEnabled=true};
            rom.InitializeLinkGameplay(); rom[0xcc8a]=rom[0xcbca]=1;
            rom[0xd240]=1; rom[0xd241]=0x6e; rom[0xcc08]=0xd0;
            int update=0,generation=0,texts=0,hold=0,maxGuards=0;
            var publication = new InteractionMovementPublication(_entities, _runtimeState);
            int[] expected=[0x1708,0x2104,0x1709,0x5a0c,0x5a0d,0x2e0c,0x2e0d,0x2105,0x170a];
            void Compare()
            {
                rom.AdvanceWarpPalette();
                if(rom[0xc2ef]==0x0c)rom.AdvanceNayruRescueWarp();
                rom.UpdateGameplay(0,0,0xff,++update,
                    beforeParts: () => InteractionMovementPublication.Seed(rom),
                    afterInteractions: () => { if (_rooms.ActiveGroup == 5) publication.Compare(rom, "Palace rescue $6e"); });
                if (rom[0xd000] == 0) rom.AdvanceScreenBoundary();
                var slots=_entities.InteractionSlots;
                var actors=_entities.EntityAdapters<PalacePossessionRoomEntity>().ToArray();
                maxGuards=System.Math.Max(maxGuards,actors.Count(actor=>actor.SubId==4));
                var capturedSlots = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"];
                foreach(var actor in actors)
                {
                    int address=0xd040+slots.RequireIndex(actor)*256;
                    ComparePalaceCapturedSlot(capturedSlots[(address >> 8) & 15], actor, rom, address, update);
                    FailIf(rom[address]==0 || rom[address+1]!=0x6e || actor.SubId!=rom[address+2] || actor.State!=rom[address+4] ||
                        actor.PrecisePosition!=new Vector2(rom.Word(address+12)/256f,rom.Word(address+10)/256f) || actor.ZFixed!=unchecked((short)rom.Word(address+14)),
                        $"Palace rescue INTERAC$6e:${actor.SubId:x2} slot${slots.RequireIndex(actor):x2} differs update={update}: port={actor.State}/{actor.PrecisePosition}/{actor.ZFixed}, speed/angle={SomariaPrivate<int>(actor,"_speed"):x2}/{SomariaPrivate<int>(actor,"_angle"):x2}; ROM={rom[address+4]}/{rom.Word(address+12)/256f},{rom.Word(address+10)/256f}/{unchecked((short)rom.Word(address+14))}, speed/angle/index={rom[address+0x10]:x2}/{rom[address+9]:x2}/{rom[address+3]:x2}.");
                }
                FailIf(_entities.RuntimeState.ReadWramByte(0xcfd0)!=rom[0xcfd0] || _player.PrecisePosition!=new Vector2(rom.Word(0xd00c)/256f,rom.Word(0xd00a)/256f),
                    $"Palace rescue signal or Link movement differs update={update}: signal={_entities.RuntimeState.ReadWramByte(0xcfd0)}/{rom[0xcfd0]}, Link={_player.PrecisePosition}/{rom.Word(0xd00c)/256f},{rom.Word(0xd00a)/256f}.");
                if(generation!=rom.TextGeneration)
                {
                    FailIf(texts>=expected.Length || rom.Word(0xcba2)!=expected[texts] || !_dialogue.IsOpen,
                        $"Palace rescue text {texts} differs: ROM=${rom.Word(0xcba2):x4}.");
                    generation=rom.TextGeneration; texts++;hold=3;
                }
                if(hold>0 && --hold==0) { _dialogue.Close();rom[0xcba0]=0; }
                rom.SelectTriggeredCutscene();
            }
            for(int limit=0;limit<2200&&!_saveData.HasGlobalFlag(0x19);limit+=2)
                StepGameplayUpdates(2,Vector2.Zero,batched:batch,afterUpdate:Compare);
            FailIf(!_saveData.HasGlobalFlag(0x19) || texts!=expected.Length || maxGuards!=6 || rom[0xc2ef]!=0x0c,
                $"Palace rescue must finish its nine source messages and six guard lanes before triggering CUTSCENE$0c: texts={texts}, guards={maxGuards}, trigger=${rom[0xcc04]:x2}.");
            FailIf(publication.Publications < 200, "Palace rescue linear/circular movement publication was not exercised.");
            StepGameplayUpdates(2,Vector2.Zero,batched:batch,afterUpdate:Compare);
            FailIf(!_roomEvents.Get<NayruRescueWarpEvent>().HasState || _rooms.ActiveGroup!=0 || _rooms.CurrentRoom.Id!=0x38,
                "Palace rescue must transfer to CUTSCENE$0c and its Maku room on the following gameplay update.");
        }
    }

    private void ComparePalaceCapturedSlot(TasObjectSlot captured, PalacePossessionRoomEntity actor, SomariaRom rom, int address, int update)
    {
        var fields = new List<(string Field, int Expected)> {
            ("id", rom[address + 1]), ("subid", rom[address + 2]), ("state", rom[address + 4]),
            ("x_fixed", rom.Word(address + 12)), ("y_fixed", rom.Word(address + 10)),
            ("z_fixed", unchecked((short)rom.Word(address + 14))) };
        fields.Add(("enabled", rom[address]));
        if (actor.Id == 0x6d)
        {
            if (actor.SubId == 0) fields.Add(("var37", rom[address + 0x37]));
            else if (actor.NativeParent is not null) fields.Add(("related_obj1", rom.Word(address + 0x16)));
            if (actor.SubId == 2 && actor.State == 2)
            {
                fields.Add(("speed", rom[address + 0x10])); fields.Add(("angle", rom[address + 9]));
                fields.Add(("counter1", rom[address + 6])); fields.Add(("counter2", rom[address + 7]));
            }
        }
        if (actor.Id == 0x6e)
        {
            if (actor.State != 0)
            {
                fields.Add(("visible_flags", rom[address + 0x1a]));
                if ((rom[address + 0x1a] & 0x80) != 0) fields.Add(("oam_flags", rom[address + 0x1c]));
                FailIf(!captured.fields.TryGetValue("visible", out var visible) ||
                    Convert.ToBoolean(visible) != ((rom[address + 0x1a] & 0x80) != 0),
                    $"Palace rescue slot {address:x4} visit {update}: actual visibility differs.");
            }
            if (actor.UsesRescueScriptMotion)
            {
                fields.Add(("speed", rom[address + 0x10]));
                fields.Add(("angle", rom[address + 9]));
                fields.Add(("counter2", rom[address + 7]));
                if (actor.SubId is 0 or 3 or 4)
                    fields.Add(("counter1", rom[address + 6]));
            }
            if (actor.SubId is 1 or 2) fields.Add(("counter1", rom[address + 6]));
            if (actor.SubId == 1 && actor.State >= 2) fields.Add(("direction", rom[address + 8]));
            if (actor.SubId == 2)
            {
                fields.Add(("speed", rom[address + 0x10]));
                fields.Add(("angle", rom[address + 9]));
            }
            if (actor.SubId == 4) fields.Add(("var03", rom[address + 3]));
        }
        foreach (var (field, expected) in fields)
            FailIf(!captured.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != expected,
                $"Palace INTERAC${actor.Id:x2}:${actor.SubId:x2} slot${address:x4} visit {update}: {field}={value}/{expected}.");
    }
}

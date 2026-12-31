
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateStoneRabbitStateZeroAdmissionRom()
    {
        foreach (bool afterD7 in new[] { false, true })
        foreach (bool veranDefeated in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            _saveData.WriteWramByte(AgesWramAddress.wEssencesObtained, (byte)(afterD7 ? 0x40 : 0));
            _saveData.SetRoomFlag(4, 0xfc, 0x80, veranDefeated);
            LoadValidationRoom(1, 0x84);
            var rabbits = _entities.EntityAdapters<StoneRabbitRoomEntity>().ToArray();
            var native = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom,
                0, (int)_player.PrecisePosition.X, (int)_player.PrecisePosition.Y);
            native[0xcc05] = 1; native.InitializeRoomInteractions();
            bool expected = afterD7 && !veranDefeated;
            int[] slots = rabbits.Select(rabbit => _entities.InteractionSlot(rabbit.Npc)).ToArray();
            FailIf(slots.Length != 3 || slots.Any(slot => slot < 0), "Stone rabbits must reserve all three native placement slots.");
            foreach (var (rabbit, index) in rabbits.Select((rabbit, i) => (rabbit, i)))
            {
                int address = 0xd040 + slots[index] * 256;
                var physical=TasObjectSlots.Capture(_gameplaySession!,_player,true).Slots["interaction"][slots[index]].fields;
                foreach(var (field,offset) in new (string,int)[] { ("enabled",0),("id",1),("subid",2),("state",4) })
                    FailIf(!physical.TryGetValue(field,out var value)||Convert.ToInt32(value)!=native[address+offset],
                        $"Stone rabbit {index}: original pending physical {field} differs.");
                FailIf(native[address] != 1 || native[address+1] != 0x4b || native[address+2] != 6 || native[address+4] != 0 ||
                    !rabbit.ReservesInitializationSlot || rabbit.Npc.Active != expected || rabbit.PendingGraphicsHeader != 0x0d,
                    $"Stone rabbit {index}: original state-zero allocation and pre-predicate graphics request are required.");
            }
            StepGameplayUpdates(1, Vector2.Zero);
            native[0xcd00] = 1; native.AdvanceInteractions();
            foreach (int slot in slots)
                FailIf((native[0xd040 + slot * 256] != 0) != expected || (_entities.InteractionSlots.Resolve(slot) is not null) != expected,
                    "Stone rabbits must retain or delete their physical slot on the native state-zero visit.");

            // Change the original prerequisite after state zero; a living
            // stone statue does not reevaluate it, and a deleted slot cannot
            // reappear until the room parser runs again.
            _saveData.WriteWramByte(AgesWramAddress.wEssencesObtained, (byte)(expected ? 0 : 0x40));
            _saveData.CommitInventoryChange();
            _saveData.SetRoomFlag(4, 0xfc, 0x80, expected);
            native[0xc6bf] = (byte)(expected ? 0 : 0x40);
            native[0xc9fc] = (byte)(expected ? 0x80 : 0);
            foreach (int slot in slots)
                FailIf((_entities.InteractionSlots.Resolve(slot) is not null) != expected,
                    "Story refresh must not release or reactivate a rabbit's native allocation.");
            _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
            native.AdvanceInteractions();
            foreach (int slot in slots)
                FailIf((native[0xd040 + slot * 256] != 0) != expected ||
                    (_entities.InteractionSlots.Resolve(slot) is not null) != expected,
                    "Stone rabbit lifetime changed after its one-time state-zero predicate.");
        }
        ReinitializeGameplayForValidation();
    }

    [Godot.IgnoreMember]
    private void ValidateRoom184StoneRabbitsAndSoldier()
    {
        const double frame = 1.0 / 60.0;
        using var fixture = new NpcInteractionValidationFixture(
            this, _player, "Room184StoneRabbitValidation", 1, 0x84);
        OracleSaveData save = fixture.Save;
        RoomSession rooms = fixture.Rooms;
        RoomEntityManager manager = fixture.Manager;
        InteractionController interactions = fixture.Interactions;
        DialogueBox dialogue = fixture.Dialogue;

        var database = new StoneRabbitDatabase(AgesGameContent.AssetRoot);

        void SetEssences(byte value)
        {
            if (save.WriteWramByte(AgesWramAddress.wEssencesObtained, value))
                save.CommitInventoryChange();
        }

        SetEssences(0x00);
        save.SetGlobalFlag(AgesGlobalFlag.Flag0b, value: false);
        save.SetGlobalFlag(
            AgesGlobalFlag.FinishedGame,
            value: false);
        save.SetRoomFlag(
            4, 0xfc, OracleSaveData.RoomFlag80, value: false);

        manager.LoadRoom(1, rooms.CurrentRoom);
        List<NpcCharacter> actors = manager.Entities<NpcCharacter>();
        FailIf(
            actors.Count != 4 ||
            actors.Take(3).Any(rabbit =>
                rabbit.BaseRecord is not
                {
                    Group: 1,
                    Room: 0x84,
                    Id: AgesInteractionId.Rabbit,
                    SubId: 0x06,
                    Var03: 0x00,
                    TextId: 0x0000,
                    Palette: 2,
                    DefaultAnimation: 0,
                    CanFace: false,
                    Implementation:
                        NpcImplementationClassification.SpecializedNative
                }) ||
            actors[3].BaseRecord is not
            {
                Group: 1,
                Room: 0x84,
                Id: AgesInteractionId.Soldier,
                SubId: 0x01,
                Var03: 0x00,
                TextId: 0x5902,
                Palette: 1,
                DefaultAnimation: 2,
                CanFace: true,
                Implementation:
                    NpcImplementationClassification.OrdinaryGeneric
            },
            "Room 1:84 did not retain three source-ordered specialized " +
            "rabbits followed by ordinary soldier $40:$01.");

        List<NpcCharacter> rabbits = actors.Take(3).ToList();
        NpcCharacter soldier = actors[3];
        Vector2[] expectedRabbitPositions =
        {
            new(0x58, 0x28),
            new(0x48, 0x40),
            new(0x68, 0x50)
        };
        FailIf(
            rabbits.Where((rabbit, index) =>
                rabbit.Position != expectedRabbitPositions[index]).Any() ||
            rabbits.Any(rabbit =>
                rabbit.Active ||
                rabbit.Visible ||
                rabbit.Record.Palette != database.Record.Palette ||
                rabbit.TextId != 0 ||
                !string.IsNullOrEmpty(rabbit.Message) ||
                rabbit.CurrentScriptAnimationSource !=
                    database.Record.Animation ||
                rabbit.CurrentAnimationOpaquePixels == 0) ||
            soldier.Position != new Vector2(0x78, 0x48) ||
            !soldier.Active ||
            !soldier.Visible ||
            PlainWords(soldier.Message) !=
                "Ambi's bombs have tremendous power!" ||
            manager.RandomCalls != 256,
            "Room 1:84's initial pre-D7 state did not suppress the three " +
            "stone rabbits, preserve their imported native presentation, " +
            "and expose soldier TX_5902 without extra RNG.");

        manager.AdvanceEntityFrames(2 * frame, _player); // $97 transfers, then $eb registers
        _player.WarpTo(
            soldier.Position + Vector2.Down * 12.0f,
            recordSafe: false);
        _player.Face(Vector2I.Up);
        FailIf(
            !soldier.CanTalkTo(_player) ||
            !SelectOrdinaryNpcAndRunObjectPass(interactions, manager, _player) ||
            !dialogue.IsOpen ||
            PlainWords(dialogue.CurrentMessage) !=
                "Ambi's bombs have tremendous power!",
            "Room 1:84's soldier did not run its TX_5902 generic NPC loop.");
        dialogue.Close();
        interactions.Update(frame, _player);

        SetEssences(0x40);
        FailIf(manager.EntityAdapters<StoneRabbitRoomEntity>().Any(),
            "Setting the D7 bit cannot resurrect previously deleted placements.");
        manager.LoadRoom(1, rooms.CurrentRoom);
        rabbits = manager.Entities<NpcCharacter>().Take(3).ToList();
        soldier = manager.Entities<NpcCharacter>()[3];
        manager.AdvanceEntityFrames(frame, _player);
        FailIf(
            rabbits.Any(rabbit =>
                !rabbit.Active ||
                !rabbit.Visible ||
                rabbit.Record.Palette != 0x06 ||
                rabbit.CurrentScriptAnimationSource !=
                    database.Record.Animation ||
                rabbit.CurrentAnimationFrame != 0 ||
                rabbit.CanTalkTo(_player) ||
                !rabbit.CurrentAnimationUsesColor(database.StonePalette[1]) &&
                !rabbit.CurrentAnimationUsesColor(database.StonePalette[2]) &&
                !rabbit.CurrentAnimationUsesColor(database.StonePalette[3])),
            "D7 essence bit $40 did not restore all three room 1:84 rabbits " +
            "with animation $06, palette PALH_a2, and no dialogue.");

        NpcCharacter firstRabbit = rabbits[0];
        FailIf(
            firstRabbit.ObjectCollisionBounds.Size !=
                new Vector2(12.0f, 12.0f) ||
            firstRabbit.LinkBlockingBounds.Size !=
                new Vector2(24.0f, 24.0f) ||
            !manager.BlocksLink(firstRabbit.Position) ||
            manager.BlocksLink(
                firstRabbit.Position + Vector2.Right * 12.0f),
            "Stone rabbit $4b:$06 did not apply objectSetCollideRadius $06 " +
            "with the strict 12-pixel combined Link boundary.");

        _player.WarpTo(firstRabbit.Position, recordSafe: false);
        manager.AdvanceEntityFrames(frame, _player);
        FailIf(
            _player.Position !=
                firstRabbit.Position + Vector2.Left * 12.0f ||
            firstRabbit.ZIndex != ObjectDrawPriority.BehindLinkZIndex,
            "interactionPushLinkAwayAndUpdateDrawPriority did not separate " +
            "Link from the first stone rabbit on its horizontal tie.");

        _player.WarpTo(
            firstRabbit.Position + Vector2.Up * 20.0f,
            recordSafe: false);
        manager.AdvanceEntityFrames(frame, _player);
        FailIf(
            firstRabbit.ZIndex != ObjectDrawPriority.InFrontOfLinkZIndex,
            "Room 1:84's stone rabbit did not move in front of Link through " +
            "the native relative-priority helper.");

        ulong rabbitFrameHash = firstRabbit.CurrentAnimationPixelHash;
        int randomCalls = manager.RandomCalls;
        _player.WarpTo(new Vector2(0x18, 0x70), recordSafe: false);
        for (int update = 0; update < 127; update++)
            manager.AdvanceEntityFrames(frame, _player);
        FailIf(
            rabbits.Any(rabbit =>
                rabbit.CurrentAnimationFrame != 0 ||
                rabbit.CurrentAnimationPixelHash != rabbitFrameHash) ||
            manager.RandomCalls != randomCalls,
            "Static stone-rabbit state advanced animation $06 or consumed " +
            "RNG during its native update loop.");

        save.SetGlobalFlag(AgesGlobalFlag.FinishedGame);
        FailIf(!soldier.Active || !soldier.Visible,
            "The story write must not retire the soldier before its physical visit.");
        manager.AdvanceEntityFrames(frame, _player);
        FailIf(manager.Entities<NpcCharacter>().Any(npc => npc.Record.Id == AgesInteractionId.Soldier) ||
            rabbits.Any(rabbit => !rabbit.Active || !rabbit.Visible),
            "GLOBALFLAG_FINISHEDGAME must delete only the soldier on its visit.");
        save.SetGlobalFlag(AgesGlobalFlag.FinishedGame, value: false);
        FailIf(manager.Entities<NpcCharacter>().Any(npc => npc.Record.Id == AgesInteractionId.Soldier),
            "A deleted soldier cannot be resurrected until room loading.");

        save.SetRoomFlag(4, 0xfc, 0x7f);
        save.SetRoomFlag(4, 0xfb, OracleSaveData.RoomFlag80);
        save.SetRoomFlag(5, 0xfc, OracleSaveData.RoomFlag80);
        save.SetRoomFlag(4, 0xfc, OracleSaveData.RoomFlag80);
        SetEssences(0x00);
        manager.AdvanceEntityFrames(frame, _player);
        FailIf(rabbits.Any(rabbit => !rabbit.Active || !rabbit.Visible),
            "The rabbit's state-zero predicate must not be re-evaluated in state one.");
        SetEssences(0x40);
        save.SetGlobalFlag(AgesGlobalFlag.Flag0b);
        manager.AdvanceEntityFrames(frame, _player);
        FailIf(rabbits.Any(rabbit => !rabbit.Active || !rabbit.Visible),
            "The ordinary soldier predicate must not affect surviving stone rabbits.");
        save.SetGlobalFlag(AgesGlobalFlag.Flag0b, value: false);

        save.SetRoomFlag(4, 0xfc, OracleSaveData.RoomFlag80);
        manager.LoadRoom(1, rooms.CurrentRoom);
        actors = manager.Entities<NpcCharacter>();
        FailIf(
            actors.Count != 4 ||
            actors.Take(3).Any(rabbit =>
                rabbit.Active ||
                rabbit.Visible ||
                rabbit.Position != expectedRabbitPositions[actors.IndexOf(rabbit)]) ||
            !actors[3].Active ||
            actors[3].Position != new Vector2(0x78, 0x48) ||
            manager.RandomCalls != randomCalls + 256,
            "Room 1:84 re-entry did not retain suppressed rabbit placement " +
            "records, the surviving soldier, source order, and one room RNG buffer.");

        fixture.Dispose();
        GD.Print(
            "Validated room 1:84's three D7-to-Veran stone rabbits and " +
            "soldier $40:$01: source order, exact positions, animation $06, " +
            "PALH_a2, $06 collision, static push/priority behavior, TX_5902, " +
            "no rabbit talk/RNG, live predicates, and re-entry suppression.");
    }
}

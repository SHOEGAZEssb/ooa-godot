namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsBombFlowerDelivery()
    {
        foreach (int occupied in new[] { 0, 29, 31 }) ReplayBombFlowerDelivery(occupied);
    }

    private void ReplayBombFlowerDelivery(int occupied)
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var session = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            EnterSeasonsNpcRoom(session, 1, 0x0a);
            var rom = new BraceletRom(session.Room, new(0x50, 0x58), 0, 0xff, game: OracleGame.Seasons);
            app.Step(5, Vector2.Zero);
            var chief = session.Entities.EntityAdapters<SeasonsTempleSmelterRoomEntity>().Single();
            var assistant = session.Entities.EntityAdapters<SeasonsTalkNpcRoomEntity>()
                .Single(actor => actor.Npc.Record.Id == 0x30 && actor.Npc.Record.SubId == 0);
            void Talk()
            {
                session.Link.WarpTo(chief.Npc.Position + new Vector2(0, 15));
                session.Link.Face(Vector2I.Up);
                app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
            }
            void WaitForText(int id)
            {
                for (int tick = 0; tick < 1200 && !session.Dialogue.IsOpen; tick++) app.Step(1, Vector2.Zero);
                FailIf(!session.Dialogue.IsOpen || session.Dialogue.SourceTextId != id,
                    $"Autumn Temple expected TX_{id:x4}, got {session.Dialogue.SourceTextId:x4}, chief state {chief.ReadByte(0x44):x2}.");
                session.Dialogue.Close();
            }
            Talk();
            WaitForText(0x2707);
            app.Step(5, Vector2.Zero);
            FailIf(session.Memory.ReadField("wDisableScreenTransitions") != 0 || session.Save.HasGlobalFlag(0x0d),
                "The Head Smelter's hint must release the exit without opening the Autumn Temple.");
            session.Inventory.GiveTreasure(TreasureId.BombFlower, 0);
            Talk();
            WaitForText(0x2708);
            // The chief and assistant occupy $d2/$d3. The later $d4 slot gets
            // its state-zero visit in the same pass as spawninteraction.
            const int childSlot = 4, state = 0x44, timeout = 240;
            var slots = session.Entities.InteractionSlots;
            for (int tick = 0; tick < timeout && slots.Resolve(childSlot) == null; tick++) app.Step(1, Vector2.Zero);
            var flower = slots.Resolve(childSlot) as SeasonsBombFlowerRoomEntity ??
                throw new InvalidOperationException("No Bomb Flower in the Head Smelter's $d4 slot.");
            FailIf(flower.Npc.Record is not { Id: 0x6f, SubId: 1, Y: 0x38, X: 0x38 } ||
                flower.ReadByte(state) != 1 || !flower.Npc.Visible,
                "Head Smelter must initialize $6f:$01 at ($38,$38) in slot $d4 on its spawn update.");
            // after the last white fade, setdisabledobjectsto11 yields before $e8, $e7, $e7.
            for (int tick = 0; tick < timeout && session.DisabledObjects != 0x11; tick++) app.Step(1, Vector2.Zero);
            FailIf(session.DisabledObjects != 0x11 || flower.ReadByte(state) != 2 || session.Rooms.PendingTileGraphics != 0,
                "The Bomb Flower did not reach the Autumn Temple rock writes.");
            rom[0xd440] = 1; rom[0xd441] = 0x6f; rom[0xd442] = 1;
            rom[0xd44b] = rom[0xd44d] = 0x38;
            rom.AdvanceInteractions(1);
            rom[0xd444] = 2;
            rom.Word(0xd458, 0x49a4); // $0b:4989 bombflower_unblockAutumnTemple + $1b
            rom.AdvanceInteractions(2);
            FailIf(rom[0xcc8a] != 0x11 || rom.Word(0xd458) != 0x49a5, "ROM did not reach the Bomb Flower writes.");
            for (int i = 0; i < occupied; i++)
            {
                byte tile = rom[0xcf33];
                FailIf(!session.Rooms.TrySetTile(0x33, tile), "Could not stage Autumn Temple tile queue.");
                rom.SetTile(0x33, tile);
            }
            int refreshes = 0;
            int initialTail = rom[0xcce0];
            byte[] rocks = [0x33, 0x32, 0x34];
            session.Entities.RoomTileChanged += () => refreshes++;
            for (int tick = 3; tick <= 4; tick++)
            {
                app.Step(1, Vector2.Zero);
                rom.AdvanceInteractions(tick);
                rom.AdvanceChangedTiles();
                int accepted = (rom[0xcce0] - initialTail) & 31;
                FailIf(flower.ReadByte(state) != rom[0xd444] || rom[0xd444] != 3 || flower.ReadByte(0x46) != rom[0xd446] ||
                    refreshes != accepted || accepted != Math.Min(rocks.Length, 31 - occupied) ||
                    session.Rooms.PendingTileGraphics != ((rom[0xcce0] - rom[0xccdf]) & 31),
                    $"Bomb Flower queue {occupied} tick {tick} state {flower.ReadByte(state)}/{rom[0xd444]}, " +
                    $"counter {flower.ReadByte(0x46)}/{rom[0xd446]}, refreshes {refreshes}.");
                foreach (byte position in rocks)
                    FailIf(session.Room.GetPackedStorageMetatile(position) != rom[0xcf00 + position] ||
                        session.Room.GetTerrainInfo(PackedPosition(position)).Collision != rom[0xce00 + position],
                        $"Bomb Flower queue {occupied} tick {tick} rock ${position:x2} differs.");
            }
            WaitForText(0x2709);
            FailIf(session.Inventory.HasTreasure(TreasureId.BombFlower) || session.Inventory.HasTreasure(TreasureId.BombFlowerLowerHalf) ||
                !session.Save.HasRoomFlag(1, 0x0a, 0x80) || !session.Save.HasGlobalFlag(0x0d),
                "The delivered Bomb Flower must consume both halves and open the Autumn Temple before TX_2709.");
            foreach (byte position in rocks)
                FailIf(session.Room.GetPackedStorageMetatile(position) != rom[0xcf00 + position] ||
                    occupied == 0 && rom[0xcf00 + position] != 0xe1, "The Bomb Flower changed a rock after the write pass.");
            app.Step(150, Vector2.Zero);
            FailIf(!chief.Finished || !assistant.Finished || session.Memory.ReadField("wDisableScreenTransitions") != 0 ||
                session.Memory.ReadField("wMenuDisabled") != 0, "Finishing the Autumn Temple event must remove both smelters and release Link.");
            EnterSeasonsNpcRoom(session, 1, 0x0a);
            app.Step(5, Vector2.Zero);
            FailIf(session.Entities.EntityAdapters<NativeNpcRoomEntity>().Any(actor => !actor.Finished && actor.Npc.Record.Id is 0x30 or 0x53),
                "The Autumn Temple smelters reappeared after the room completion flag.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsBombFlowerPickupRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var session = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            var inventory = session.Inventory;
            var memory = session.Memory;
            inventory.GiveTreasure(TreasureId.Bracelet, 1);
            inventory.EquipA(TreasureId.Bracelet);
            void Enter()
            {
                EnterSeasonsNpcRoom(session, 1, 0x69);
                session.Link.WarpTo(new(0x88, 0x35));
                session.Link.Face(Vector2I.Up);
                app.Step(3, Vector2.Zero);
            }
            Enter();
            var flower = session.Entities.EntityAdapters<SeasonsBombFlowerRoomEntity>().Single(actor => !actor.Finished);
            var original = flower.Npc.Position;
            var native = new BraceletRom(session.Room, session.Link.Position, 0, 0xff, game: OracleGame.Seasons);
            native.LoadSave(session.Save);
            native[0xcc49] = 1;
            native[0xd140] = 1;
            native[0xd141] = 0x6f;
            native[0xd14b] = (byte)original.Y;
            native[0xd14d] = (byte)original.X;
            native.AdvanceInteractions(0);
            FailIf(native[0xd144] != 1 || original != new Vector2(0x88, 0x28) ||
                session.Room.GetMetatile(original) != 0, "Seasons Bomb Flower $1:69 did not initialize at its source placement.");
            app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
            FailIf(flower.ReadByte(0x44) != 2 || flower.ReadByte(0x45) != 1 ||
                memory.ReadField("wDisabledObjects") != 0x1c || session.Room.GetMetatile(original) != 0xe1 ||
                inventory.HasTreasure(TreasureId.BombFlower), "The Bracelet must dig the Bomb Flower before awarding it.");
            native[0xd144] = 2;
            native.AdvanceInteractions(1);
            FailIf(native[0xd145] != 1 || native[memory.FieldAddress("wDisabledObjects")] != 0x1c,
                "The Seasons ROM did not begin lifting INTERAC $6f:$00.");
            native[memory.FieldAddress("wLinkGrabState")] = 0x83;
            native.AdvanceInteractions(2);
            for (int tick = 0; tick < 40 && !session.Dialogue.IsOpen; tick++)
                app.Step(1, Vector2.Zero, held: ["attack"]);
            FailIf(!session.Dialogue.IsOpen || session.Dialogue.SourceTextId != 0x003c ||
                flower.ReadByte(0x45) != native[0xd145] || !session.Save.HasRoomFlag(1, 0x69, 0x20),
                "Lifting the Bomb Flower must display TX_003c and mark the pickup.");
            foreach (int treasure in new[] { TreasureId.BombFlower, TreasureId.BombFlowerLowerHalf })
            {
                int address = memory.FieldAddress("wObtainedTreasureFlags") + (treasure >> 3);
                FailIf(!inventory.HasTreasure(treasure) || (native[address] & (1 << (treasure & 7))) == 0,
                    $"Seasons Bomb Flower grant lost original treasure ${treasure:x2}.");
            }
            foreach (var field in new[] { "wDisabledObjects", "wMenuDisabled" })
                FailIf(memory.ReadField(field) != 0x81 || native[memory.FieldAddress(field)] != 0x81,
                    $"Seasons Bomb Flower pickup lost {field} during text.");
            session.Dialogue.Close();
            app.Step(3, Vector2.Zero);
            FailIf(!flower.Finished || memory.ReadField("wDisabledObjects") != 0 || memory.ReadField("wMenuDisabled") != 0,
                "Bomb Flower text did not release Link and delete its interaction.");
            foreach (bool marked in new[] { false, true })
            {
                session.Save.SetRoomFlag(1, 0x69, 0x20, marked);
                if (marked) inventory.LoseTreasure(TreasureId.BombFlower);
                Enter();
                FailIf(session.Entities.EntityAdapters<SeasonsBombFlowerRoomEntity>().Any(actor => !actor.Finished),
                    $"Bomb Flower reappeared with its room flag {marked} and ownership {!marked}.");
            }
        }
        finally { root.Free(); }
    }
}

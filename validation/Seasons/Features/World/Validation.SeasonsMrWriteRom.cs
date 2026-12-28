namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsMrWriteRom()
    {
        const int group = 3, room = 0xa4, torchPosition = 0x36, litTile = 0x09;
        const int flags = 0xc8a4, completed = 0x40, torchCount = 0xcca9, disabled = 0xcca4;
        const int menuDisabled = 0xcc02, torchPart = 0x06, firstHint = 0x0b02, hintCount = 16;
        const int textActive = 0xcba0, textIndex = 0xcba2, textOffset = 0x400;
        const int tradeFlags = 0xc69a, tradeMask = 2, tradeItem = 0xc6bc;
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Inventory.GiveTreasure(TreasureId.SeedSatchel, 1);
            s.Inventory.GiveTreasure(TreasureId.EmberSeeds, 8);
            s.Inventory.SelectSatchelSeeds(0);
            s.Inventory.EquipA(TreasureId.SeedSatchel);
            s.Inventory.EquipB(0);
            s.Save.SetRoomFlag(group, room, completed, false);
            var slots = s.Entities.PartSlots;

            BraceletRom Enter()
            {
                if (!s.Save.HasRoomFlag(group, room, completed))
                    s.LoadRoom(room, 0, group: group);
                else
                {
                    s.LoadRoom(0xf9, 0);
                    s.Link.WarpTo(PackedPosition(0x43));
                    for (int i = 0; i < 80 && !s.Transitions.IsTransitioning; i++) app.Step(1, Vector2.Up);
                    for (int i = 0; i < 160 && s.Transitions.IsTransitioning; i++) app.Step(1, Vector2.Zero);
                    FailIf(s.Rooms.ActiveGroup != group || s.RoomId != room,
                        "Seasons $0:$f9 door $33 must lead to Mr. Write in $3:$a4.");
                }
                s.Link.WarpTo(new(80, 66));
                s.Link.Face(Vector2I.Up);
                var native = new BraceletRom(s.Room, s.Link.Position, ObjectDirection.Up,
                    s.Inventory.ActiveRing, game: OracleGame.Seasons);
                native.LoadSave(s.Save);
                native.InitializeWalkingAnimation();
                native.SetNativeByte(0xcc49, group);
                native.SetNativeByte(0xcc4c, room);
                native[0xcd00] = 1;
                native.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(group, room));
                FailIf(native[0xd241] != 0x2c || native[0xd242] != 0 ||
                    s.Entities.InteractionSlots.Resolve(2) is not NativeNpcRoomEntity { Npc.Record.Id: 0x2c },
                    "Seasons $3:$a4 expected Mr. Write $2c:$00 in slot 2.");
                return native;
            }

            var rom = Enter();
            // A full PART pool only suppresses the state-zero allocation. Freeing a slot later cannot retry it.
            var reservations = new List<EnemyAiSlotReservation>();
            try
            {
                for (int i = 0; i < ObjectSlotPool.Capacity; i++)
                {
                    var reserved = new EnemyAiSlotReservation();
                    reservations.Add(reserved);
                    slots.Bind(reserved, i);
                    rom[0xd0c0 + i * 256] = 1;
                }
                rom.AdvanceInteractions(s.FrameCounter);
                app.Step(1, Vector2.Zero);
            }
            finally
            {
                foreach (var reserved in reservations) { slots.Release(reserved); reserved.Node.Free(); }
                for (int i = 0; i < ObjectSlotPool.Capacity; i++) rom[0xd0c0 + i * 256] = 0;
            }
            rom.AdvanceInteractions(s.FrameCounter);
            app.Step(1, Vector2.Zero);
            FailIf(slots.Resolve(0) != null || rom[0xd0c0] != 0 || rom[0xd244] != 1,
                "Seasons $2c:$00 must skip the torch when all PART slots are occupied.");

            rom = Enter();
            int update = 0;
            int? hintDrawOffset = null;
            void Step(bool attack = false)
            {
                app.Step(1, Vector2.Zero, held: attack ? ["attack"] : [], pressed: attack ? ["attack"] : []);
                rom.UpdateLinkItems(s.FrameCounter, attack ? 1 : 0, interactions: true, parts: true);
                rom.AdvanceChangedTiles();
                string at = $"Seasons $3:$a4 $2c:$00 update {++update}";
                var npc = (NativeNpcRoomEntity)s.Entities.InteractionSlots.Resolve(2)!;
                int menu = s.Memory.ReadField("wMenuDisabled");
                FailIf(npc.ReadByte(0x46) != rom[0xd246] || menu != rom.ReadNativeByte(menuDisabled),
                    $"{at} wait {npc.ReadByte(0x46)}/{rom[0xd246]}, menu ${menu:x2}/${rom.ReadNativeByte(menuDisabled):x2}.");
                if (hintDrawOffset is int offset)
                {
                    var random = s.Entities.Random.CaptureState();
                    FailIf(npc.ReadByte(0x72) != rom[0xd272] || npc.ReadByte(0x73) != rom[0xd273],
                        $"{at} hint text word ${npc.Npc.TextId:x4}/${rom.Word(0xd272):x4}.");
                    FailIf(random.Calls - offset != rom.RandomCalls || random.Rng1 != rom[0xff94] || random.Rng2 != rom[0xff95],
                        $"{at} hint RNG differs after {random.Calls - offset}/{rom.RandomCalls} draws.");
                }
                var torch = slots.Resolve(0) as LightableTorchRoomEntity;
                int tile = s.Room.GetMetatile(PackedPosition(torchPosition));
                FailIf((torch != null) != (rom[0xd0c0] != 0 && rom[0xd0c1] == torchPart) ||
                    torch != null && (torch.PackedPosition != torchPosition ||
                        rom[0xd0cb] != torch.Position.Y || rom[0xd0cd] != torch.Position.X ||
                        torch.Initialized != (rom[0xd0c4] != 0)) ||
                    tile != rom[0xcf00 + torchPosition],
                    $"{at} torch {torch?.Initialized}/${rom[0xd0c1]:x2}:{rom[0xd0c4]}, tile ${tile:x2}/${rom[0xcf36]:x2}.");
                int? trade = (rom.ReadNativeByte(tradeFlags) & tradeMask) != 0 ? rom.ReadNativeByte(tradeItem) : null;
                int mask = s.Memory.ReadField("wDisabledObjects");
                FailIf(s.Save.GetRoomFlags(group, room) != rom.ReadNativeByte(flags) ||
                    s.Inventory.ObtainedTradeItem != trade || mask != rom.ReadNativeByte(disabled),
                    $"{at} flags ${s.Save.GetRoomFlags(group, room):x2}/${rom.ReadNativeByte(flags):x2}, " +
                    $"trade {s.Inventory.ObtainedTradeItem}/{trade}, disabled ${mask:x2}/${rom.ReadNativeByte(disabled):x2}.");
                int text = rom.ReadNativeByte(textIndex) + (rom.ReadNativeByte(textIndex + 1) << 8) - textOffset;
                FailIf(s.Dialogue.IsOpen != (rom.ReadNativeByte(textActive) != 0) ||
                    s.Dialogue.IsOpen && s.Dialogue.SourceTextId != text,
                    $"{at} text {s.Dialogue.IsOpen} TX_{s.Dialogue.SourceTextId:x4}/{rom.ReadNativeByte(textActive)} TX_{text:x4}.");
            }

            // Supply textbox completion at the same boundary in both interaction passes.
            void Dismiss()
            {
                s.Dialogue.Close();
                rom.SetNativeByte(textActive, 0);
            }
            void Talk()
            {
                for (int i = 0; i < 8; i++) Step();
                Step(true);
                for (int i = 0; i < 12 && !s.Dialogue.IsOpen; i++) Step();
                FailIf(!s.Dialogue.IsOpen, "Seasons $2c:$00 did not answer the A button.");
            }
            Talk();
            FailIf(s.Dialogue.SourceTextId != 0x0b00 || slots.Resolve(0) is not LightableTorchRoomEntity,
                "Mr. Write must request a light with TX_0b00 before the trade.");
            Dismiss();
            for (int i = 0; i < 8; i++) Step();
            s.Link.WarpTo(PackedPosition(0x46));
            s.Link.Face(Vector2I.Up);
            rom.Word(0xd00c, (int)s.Link.Position.X << 8);
            rom.Word(0xd00a, (int)s.Link.Position.Y << 8);
            Step(true);
            for (int i = 0; i < 120 && !s.Dialogue.IsOpen; i++) Step();
            FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != 0x0b01 ||
                rom.ReadNativeByte(torchCount) != 1 || s.Room.GetMetatile(PackedPosition(torchPosition)) != litTile,
                "Seasons $2c:$00 expected TX_0b01 after lighting PART $06 with an Ember Seed.");
            Dismiss();
            for (int i = 0; i < 180 && !s.Save.HasRoomFlag(group, room, completed); i++)
            {
                Step();
                if (s.Dialogue.IsOpen) Dismiss();
            }
            Step();
            FailIf(!s.Save.HasRoomFlag(group, room, completed) || s.Inventory.ObtainedTradeItem != 0 ||
                s.Memory.ReadField("wDisabledObjects") != 0, "Mr. Write must give the Cuccodex and restore input.");

            rom = Enter();
            FailIf(s.Room.GetMetatile(PackedPosition(torchPosition)) != litTile,
                "The $0:$f9 door must restore tile $09 at $36 after the trade.");
            for (int i = 0; i < hintCount; i++)
            {
                // With high byte 1, each of these seeds advances by 3 and the low nibble spans all hints.
                var seed = s.Entities.Random.CaptureState() with { Rng1 = (byte)(0x10 + i), Rng2 = 1 };
                s.Entities.Random.RestoreState(seed);
                rom[0xff94] = seed.Rng1;
                rom[0xff95] = seed.Rng2;
                hintDrawOffset = seed.Calls - rom.RandomCalls;
                Talk();
                int expected = firstHint + (rom[0xff94] & 0x0f);
                FailIf(slots.Resolve(0) != null || s.Dialogue.SourceTextId != expected || s.Entities.Random.Calls - seed.Calls != 1,
                    $"Mr. Write must omit PART $06 and draw one hint TX_{expected:x4} on return.");
                Dismiss();
                Step();
            }
        }
        finally { root.Free(); }
    }
}

namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsMooshPitTutorialPlacementRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s = root._seasonsGameplay!;
            var world = s.Entities;
            var app = new ApplicationValidationFixture(root);
            const int room = 0xa1;
            s.LoadRoom(room, 0);
            s.Link.WarpTo(new(72, 72));
            var rom = new BraceletRom(s.Room, s.Link.Position, ObjectDirection.Up, 0xff, game: OracleGame.Seasons);
            rom.LoadSave(s.Save);
            rom[0xcd00] = 1;
            rom.GeneratePlacementBuffer();
            rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(0, room));
            var marker = world.Entities<CompanionTutorialRoomEntity>().Single();
            int slot = 0xd040 + world.InteractionSlot(marker) * 256;
            FailIf(marker.Record.SubId != 4 || marker.Record.RequiredCompanion != SpecialObjectId.Moosh ||
                rom[slot + 1] != InteractionId.CompanionTutorial || rom[slot + 2] != 4,
                "The native Moosh pit tutorial placement must allocate its shared controller.");
            foreach (var enemy in world.EnemySlots.OccupiedSlots().ToArray())
                world.RetireEntity(enemy.Entity);
            for (int i = 0; i < 16; i++) rom[0xd080 + i * 256] = 0;
            app.Step(3, Vector2.Zero, batched: batched, afterUpdate: () =>
            {
                rom.AdvanceInteractions(world.FrameCounter);
                var actual = TasObjectSlots.Capture(root._gameplaySession!, s.Link, true).Slots["interaction"][(slot >> 8) & 15];
                FailIf(!actual.fields.TryGetValue("enabled", out var enabled) || Convert.ToInt32(enabled) != rom[slot],
                    "The original Moosh tutorial physical allocation must remain enabled.");
                FailIf(marker.Finished || rom[slot] == 0 || marker.State != rom[slot + 4] ||
                    s.Dialogue.IsOpen || rom[0xcba0] != 0,
                    "The original tutorial remains in state 2 without a companion, without opening text.");
            });
        });
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsRickyTutorialsAndDepartureRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            void LoadRiding(int room, Vector2 position)
            {
                s.Link.WarpTo(position);
                CompanionRuntimeState.BeginAnimalRide(s.Memory, s.Save, SpecialObjectId.Ricky, position, ObjectDirection.Up);
                s.LoadRoom(room, 0);
            }

            foreach (var (room, subid, y, x, text) in new[] { (0x74, 0, 0x38, 0x30, 0x200d), (0x93, 1, 0x28, 0x48, 0x200e) })
            {
                int before = subid == 0 ? y : y + 1;
                int after = subid == 0 ? y + 1 : y;
                int entryY = subid == 0 ? 0x18 : 0x68;
                LoadRiding(room, new(x, entryY));
                var rom = new DialogueRom(s.Save);
                rom[0xd140] = 1; rom[0xd141] = 0xd0; rom[0xd142] = (byte)subid;
                rom[0xd14b] = (byte)y; rom[0xd14d] = (byte)x;
                rom[0xd100] = 1; rom[0xd101] = SpecialObjectId.Ricky;
                rom[0xd00b] = rom[0xd10b] = (byte)entryY;
                rom[0xcc48] = 0xd1;
                rom.AdvanceTalkInteractions(0);
                int? romText = rom.AdvanceTalkInteractions(0);
                app.Step(2, Vector2.Zero);
                FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != text || romText != text,
                    $"Ricky tutorial in 0:{room:x2}: expected TX_{text:x4}, port {s.Dialogue.SourceTextId:x4}, ROM {romText:x4}.");
                int textboxY = rom[0xcbac] switch { 0 => 24, 2 => 96, var value => throw new InvalidOperationException($"Unexpected ROM textbox position ${value:x2}.") };
                FailIf(s.Dialogue.Position.Y != textboxY,
                    $"Ricky tutorial in 0:{room:x2}: textbox Y {s.Dialogue.Position.Y}, ROM {textboxY} with Link at {s.Link.Position}.");
                s.Dialogue.Close(); rom[0xcba0] = 0;
                var marker = s.Entities.Entities<CompanionTutorialRoomEntity>().Single();
                foreach (int observedY in new[] { before, after })
                {
                    CompanionRuntimeState.Update(s.Memory, SpecialObjectId.Ricky, new(x, observedY), ObjectDirection.Up);
                    rom[0xd10b] = (byte)observedY;
                    marker.UpdateFrame(new(s.Link, 2, false), []); rom.InitializeNpcInteractions();
                    FailIf(s.Save.ReadField("wCompanionTutorialTextShown") != rom[0xc646],
                        $"Tutorial 0:{room:x2} at Y=${observedY:x2}: flags port {s.Save.ReadField("wCompanionTutorialTextShown"):x2}, ROM {rom[0xc646]:x2}.");
                }
                LoadRiding(room, new(x, before));
                app.Step(3, Vector2.Zero);
                FailIf(s.Dialogue.IsOpen, $"Completed tutorial in 0:{room:x2} repeated.");
            }

            foreach (bool permanent in new[] { true, false })
            {
                s.Inventory.AssignAnimalCompanion(permanent ? SpecialObjectId.Ricky : SpecialObjectId.Moosh);
                LoadRiding(0x93, new(0x58, 8));
                for (int i = 0; i < 180 && !s.Transitions.IsTransitioning; i++) app.Step(1, Vector2.Up);
                for (int i = 0; i < 120 && s.Transitions.IsTransitioning; i++) app.Step(1, Vector2.Zero);
                FailIf(s.RoomId != 0x83, $"Ricky did not scroll into 0:83 from the cliff at {s.Link.Position}.");
                var body = s.Entities.Entities<RickyCompanionRoomEntity>().Single();
                // north edge yh=$06, retained low byte $c0. func_4493 adds $70 to the mounted Y.
                var arrival = new Vector2(0x58, 0x76 + 0.75f);
                FailIf(body.PrecisePosition != arrival, $"Ricky's northbound pack arrival {body.PrecisePosition} differs from {arrival}.");
                var rom = new BraceletRom(s.Room, arrival, 0, 0xff, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom[0xd100] = 1; rom[0xd101] = SpecialObjectId.Ricky;
                rom[0xd104] = AnimalCompanionState.Riding;
                rom.Word(0xd10a, (int)(arrival.Y * 256));
                rom.Word(0xd10c, (int)(arrival.X * 256));
                rom.SetNativeByte(0xcc48, 0xd1);
                rom[0xd140] = 1; rom[0xd141] = 0x71;
                rom.AdvanceInteractions(0);
                if (permanent)
                {
                    app.Step(4, Vector2.Zero);
                    FailIf(rom[0xd140] != 0 || !s.Link.CompanionRideActive || body.Phase == RickyCompanionPhase.Scripted || s.Dialogue.IsOpen,
                        "Permanent Ricky must stay mounted in 0:83.");
                    continue;
                }
                int nativeTick = 0;
                for (; nativeTick < 600 && rom.ReadNativeByte(0xcba0) == 0; nativeTick++)
                    rom.UpdateLinkItems(nativeTick, 0, interactions: true);
                for (int i = 0; i < 600 && !s.Dialogue.IsOpen; i++) app.Step(1, Vector2.Zero);
                int farewell = rom.ReadNativeByte(0xcba2) + (rom.ReadNativeByte(0xcba3) << 8) - 0x400;
                FailIf(farewell != 0x2003 || s.Dialogue.SourceTextId != farewell || !s.Dialogue.IsOpen ||
                    s.Link.CompanionRideActive || s.Link.CompanionJumpActive || s.Memory.ReadField("wLinkObjectIndex") != rom.ReadNativeByte(0xcc48),
                    $"Ricky farewell: port TX_{s.Dialogue.SourceTextId:x4} stage {s.Memory.ReadWramByte(0xd103)}, ROM TX_{farewell:x4} stage {rom[0xd103]}.");
                var nativeLanding = new Vector2(rom[0xd00d], rom[0xd00b]);
                FailIf(s.Link.Position != nativeLanding || s.Link.FacingVector != Vector2I.Right ||
                    body.PrecisePosition != new Vector2(rom.Word(0xd10c), rom.Word(0xd10a)) / 256,
                    $"Ricky dismount: Link {s.Link.Position}, ROM {nativeLanding}; Ricky {body.PrecisePosition}, ROM ({rom[0xd10d]}, {rom[0xd10b]}).");
                s.Dialogue.Close(); rom.SetNativeByte(0xcba0, 0);
                bool sawPunch = false;
                int[] departureBytes = [0xd100, 0xd103, 0xd10b, 0xd10d, 0xd13e, 0xd13f];
                for (int i = 0; i < 600 && rom[0xd100] != 0; i++)
                {
                    rom.UpdateLinkItems(++nativeTick, 0, interactions: true);
                    app.Step(1, Vector2.Zero);
                    sawPunch |= rom[0xd103] == 7;
                    foreach (int address in departureBytes)
                        FailIf(s.Memory.ReadWramByte(address) != rom[address],
                            $"Ricky leaving, update {i + 1}, ${address:x4}: port {s.Memory.ReadWramByte(address):x2}, ROM {rom[address]:x2}.");
                }
                FailIf(!sawPunch || rom[0xd100] != 0 || CompanionRuntimeState.AnyActive(s.Memory) || s.DisabledObjects != 0 ||
                    s.Memory.ReadField("wMenuDisabled") != 0 || s.Inventory.AnimalCompanion != SpecialObjectId.Moosh,
                    $"Temporary Ricky must leave and release Link; port stage {s.Memory.ReadWramByte(0xd103)}, ROM {rom[0xd103]}.");
                var landed = s.Link.Position;
                app.Step(8, Vector2.Right);
                FailIf(s.Link.Position.X <= landed.X, "Link must accept walking input after the departure.");
                s.LoadRoom(0x83, 0);
                app.Step(4, Vector2.Zero);
                FailIf(s.Entities.EntityAdapters<SeasonsCompanionInteraction>().Any(actor => !actor.Finished) ||
                    s.Dialogue.IsOpen || s.DisabledObjects != 0, "Entering 0:83 on foot must retire the farewell trigger.");
            }
        }
        finally { root.Free(); }
    }
}

namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsDimitriDismountTutorialRom()
    {
        foreach (bool mounted in new[] { false, true })
            WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
            {
                var s = root._seasonsGameplay!;
                const int room = 0xc2;
                var entry = new Vector2(0x68, 0x18);
                s.Inventory.AssignAnimalCompanion(SpecialObjectId.Dimitri);
                s.Link.WarpTo(entry);
                if (mounted)
                {
                    CompanionRuntimeState.BeginAnimalRide(s.Memory, s.Save, SpecialObjectId.Dimitri, entry, ObjectDirection.Right);
                    s.Memory.SetWramByte(0xd110, 0x28); s.Memory.SetWramByte(0xd11a, 0x81);
                }
                s.LoadRoom(room, 0);
                var world = s.Entities;
                var markers = world.Entities<CompanionTutorialRoomEntity>().OrderBy(marker => marker.Record.Order).ToArray();
                FailIf(markers.Length != 2 || markers[0].Record.SubId != 2 || markers[1].Record.SubId != 5,
                    "Seasons room $c2 must allocate both native companion tutorial placements, in source order.");
                var rom = new BraceletRom(s.Room, s.Link.PrecisePosition, ObjectDirection.Right, 0xff, game:OracleGame.Seasons);
                rom.LoadSave(s.Save); rom.InitializeWalkingAnimation(); rom[0xcd00] = 1;
                rom.GeneratePlacementBuffer(); rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(0, room));
                var slots = markers.Select(marker => 0xd040 + world.InteractionSlot(marker) * 256).ToArray();
                for (int i = 0; i < slots.Length; i++)
                    FailIf(rom[slots[i]] == 0 || rom[slots[i] + 1] != InteractionId.CompanionTutorial || rom[slots[i] + 2] != markers[i].Record.SubId,
                        "Native room parser and clone must agree on physical tutorial allocation.");
                foreach (var enemy in world.EnemySlots.OccupiedSlots().ToArray()) world.RetireEntity(enemy.Entity);
                for (int i = 0; i < 16; i++) rom[0xd080 + i * 256] = 0;
                if (mounted)
                {
                    rom[0xd000] = 3; rom[0xd001] = 9; rom[0xd004] = 1;
                    rom.SetNativeByte(0xcc48, 0xd1);
                    for (int offset = 0; offset < 64; offset++) rom[0xd100 + offset] = s.Memory.ReadWramByte(0xd100 + offset);
                }
                var app = new ApplicationValidationFixture(root);
                for (int tick = 1; tick <= 2; tick++)
                {
                    app.Step(1, Vector2.Zero, batched:batched);
                    rom.UpdateLinkItems(world.FrameCounter, 0, interactions:true);
                    for (int i = 0; i < markers.Length; i++)
                        FailIf(markers[i].Finished != (rom[slots[i]] == 0) ||
                            !markers[i].Finished && markers[i].State != rom[slots[i] + 4],
                            $"Dimitri tutorial slot {i} native lifecycle differs at update {tick}.");
                    FailIf(s.Memory.ReadField("wForceCompanionDismount") != rom.ReadNativeByte(0xccb1) ||
                        s.Memory.ReadField("wForceCompanionDismount") != (mounted && tick == 2 ? 2 : 0) ||
                        s.Dialogue.IsOpen != (rom.ReadNativeByte(0xcba0) != 0),
                        $"Dimitri tutorial mounted={mounted} update {tick}: native forced dismount/text gate differs.");
                }
                if (!mounted) return;
                FailIf(s.Dialogue.SourceTextId != 0x2121 || rom.Word(0xcba2) - 0x400 != 0x2121,
                    "Native mounted Dimitri tutorial must request TX_2121.");
                s.Dialogue.Close(); rom.SetNativeByte(0xcba0, 0);
                app.Step(1, Vector2.Zero, batched:batched);
                rom.UpdateLinkItems(world.FrameCounter, 0, interactions:true);
                FailIf(s.Memory.ReadWramByte(0xd104) != rom[0xd104] || rom[0xd104] != 6,
                    "Dimitri's forced dismount must begin on the first eligible update after text.");
            });
    }
}

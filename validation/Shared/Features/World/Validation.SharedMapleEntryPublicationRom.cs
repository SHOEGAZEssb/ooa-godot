namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedMapleEntryPublicationRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        WithGameplayCheckpoint(game, (root, batched) =>
        {
            var session = root._gameplaySession!;
            var rooms = session.Rooms;
            var world = session.Entities;
            var memory = rooms.RuntimeState;
            var save = rooms.SaveData;
            world.Clear();
            CompanionRuntimeState.ForgetRemembered(memory);
            for (int address = 0xd100; address < 0xd140; address++) memory.SetWramByte(address, 0);
            memory.SetField("wcc85", 0);
            save.WriteField("wAnimalCompanion", 0x0b);
            save.SetMapleKillCounter(30);
            if (game == OracleGame.Ages) root.LoadDebugRoom(0, 1);
            else root._seasonsGameplay!.DebugTravel(0, 0x12);
            var maple = world.Entities<MapleEncounter>().Single();
            var player = root._scene.Player;
            player.WarpTo(new(80, 80));
            player.BeginCutsceneControl();
            var fixture = new ApplicationValidationFixture(root);
            var native = new BraceletRom(rooms.CurrentRoom, player.Position, 0, 0xff, game: game);
            native.LoadSave(save);
            for (int address = 0xd100; address < 0xd140; address++) native[address] = memory.ReadWramByte(address);
            var rng = world.Random.CaptureState();
            native[0xff94] = rng.Rng1;
            native[0xff95] = rng.Rng2;
            native.SetNativeByte(memory.FieldAddress("wScrollMode"), 1);
            native.SetNativeByte(memory.FieldAddress("wDisabledObjects"), 0);
            memory.SetField("wScrollMode", 1);
            memory.SetField("wDisabledObjects", 0);
            int[] addresses = [0xd103, 0xd104, 0xd106, 0xd107, 0xd109, 0xd110, 0xd11a, 0xd120, 0xd121];
            for (int tick = 0; tick < 16; tick++)
            {
                fixture.Step(1, Vector2.Zero, batched: batched);
                native.AdvanceMaple();
                foreach (int address in addresses)
                    FailIf(memory.ReadWramByte(address) != native[address],
                        $"{game}: Maple entry update {tick}, field ${address:x4} = ${memory.ReadWramByte(address):x2} vs ${native[address]:x2}.");
                var actual = world.Random.CaptureState();
                FailIf(actual.Rng1 != native[0xff94] || actual.Rng2 != native[0xff95],
                    $"{game}: Maple entry update {tick} changed the shared RNG.");
            }
            FailIf(maple.Stage != MapleEncounterStage.Flying, $"{game}: native entry delay did not hand off to flight.");
            // A departing encounter owns $d1 until the scroll cleanup. The
            // common draw boundary must clear visibility before retirement.
            var destination = rooms.Load(0, game == OracleGame.Ages ? 2 : 0x13);
            world.BeginScreenTransition(0, destination, new(160, 0), player);
            FailIf(memory.ReadWramByte(0xd100) != 2 || !world.OutgoingEntities<MapleEncounter>().Contains(maple),
                $"{game}: Maple must retain the outgoing physical special slot.");
            world.SetScreenTransitionOffsets(new(-256, 0), Vector2.Zero);
            byte expected = NativeScrollDrawFlags(game, 2, 0xc0, new Vector2(native[0xd10d],native[0xd10b]),
                new Vector2(256, 0), 0xd100);
            world.ApplyNativeScrollDrawBoundary();
            FailIf(expected != 0 || memory.ReadWramByte(0xd11a) != expected || maple.Visible || memory.ReadWramByte(0xd100) != 2,
                $"{game}: outgoing Maple must lose native visibility at the draw boundary without premature deletion.");
        });
    }
}

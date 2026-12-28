namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedRickyLandingDropRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var world = session.Entities;
                var player = root._scene.Player;
                var memory = rooms.RuntimeState;
                var room = rooms.CurrentRoom;
                world.Clear();
                player.Inventory.EquipA(0);
                player.Inventory.EquipB(0);
                byte floor = (byte)Enumerable.Range(0, 256).First(tile => room.GetCollision((byte)tile) == 0 &&
                    TilePropertyDatabase.For(rooms.AssetRoot).Type(room.ActiveCollisions, (byte)tile) == TerrainType.Normal &&
                    TilePropertyDatabase.For(rooms.AssetRoot).Hazard(room.ActiveCollisions, (byte)tile) == HazardType.None);
                for (int y = 2; y <= 6; y++)
                for (int x = 2; x <= 6; x++)
                    room.SetPositionTileAndCollision(new(x * 16 + 8, y * 16 + 8), floor, 0, 0);
                var rules = BreakableTileDatabase.For(rooms.AssetRoot);
                byte bush = (byte)Enumerable.Range(0, 256).First(tile =>
                    rules.TryGet(room.ActiveCollisions, tile, out var record) &&
                    record.AllowsSource(BreakableTileDatabase.SourceRickyLanded) && record.Drop != 0 && record.Replacement != 0);
                FailIf(!rules.TryGet(room.ActiveCollisions, bush, out var row), $"{game}: no native landing breakable.");
                var start = new Vector2(72, 64);
                const int direction = ObjectDirection.Down, part = 0xd0c0;
                room.SetPositionTileAndCollision(new(72, 72), bush, room.GetCollision(bush), 0);
                player.WarpTo(start);
                player.Face(Vector2I.Down);
                var ricky = world.Spawn<RickyCompanionRoomEntity>(new RickyCompanionSpawn(start, direction, room.Group, room.Id, Riding: true));
                CompanionRuntimeState.BeginAnimalRide(memory, rooms.SaveData, SpecialObjectId.Ricky, start, direction);
                memory.SetWramByte(0xd104, 5);
                memory.SetWramByte(0xd105, 3);
                memory.SetWramByte(0xd109, 16);
                ricky.ContinueNativePresentation(player, frame: 0, counter: 1, mounting: false);
                ricky.UpdatePlayerForcedMovement(player);
                memory.SetField("wccaa", 0xff);

                var baseline = world.Random.CaptureState();
                var probe = new OracleRandom();
                OracleRandomState? seed = null;
                for (int i = 0; i < 256; i++)
                {
                    var candidate = baseline with { Rng1 = (byte)i, Rng2 = 1 };
                    probe.RestoreState(candidate);
                    if (world.ItemDrops.DecideBreakableDrop(row.Drop, probe, player.Inventory, rooms.SaveData) == ItemDropDatabase.OneRupee)
                    { seed = candidate; break; }
                }
                FailIf(seed is null, $"{game}: no deterministic native bush rupee.");
                world.Random.RestoreState(seed!.Value);
                world.ObjectGraphics.ClearResidentHeaders();
                var native = new BraceletRom(room, player.PrecisePosition, direction, 0xff, game: game);
                native.LoadSave(rooms.SaveData);
                native.InitializeWalkingAnimation();
                native[0xcc2d] = (byte)room.Group;
                native[0xcd00] = 1;
                native[0xd001] = 9;
                native.SetNativeByte(game == OracleGame.Ages ? 0xcc2c : 0xcc48, 0xd1);
                native.SetNativeByte(memory.FieldAddress("wccaa"), 0xff);
                for (int offset = 0; offset < 64; offset++) native[0xd100 + offset] = memory.ReadWramByte(0xd100 + offset);
                native[0xff94] = seed.Value.Rng1;
                native[0xff95] = seed.Value.Rng2;

                // A cold PART graphics load must suspend the landing's own
                // object pass, not the following logical update.
                var app = new ApplicationValidationFixture(root);
                native.UpdateCombatFrame(world.FrameCounter + 1, 0, interactions: true);
                native.AdvanceChangedTiles();
                app.StepHostUpdates(1, Vector2.Zero, batched: batched);
                FailIf(!session.ObjectPassSuspended || world.PartSlots.Resolve(0) is not ItemDropRoomEntity,
                    $"{game}: landing must allocate its drop before the PART graphics continuation.");
                byte playtime = rooms.SaveData.ReadField("wPlaytimeCounter");
                app.StepHostUpdates(1, Vector2.Zero, batched: batched);
                FailIf(session.ObjectPassSuspended || rooms.SaveData.ReadField("wPlaytimeCounter") != playtime,
                    $"{game}: graphics continuation must finish the same logical visit.");
                var slot = TasObjectSlots.Capture(session, player, true).Slots["part"][0];
                FailIf(native[part] == 0 || native[part + 4] != 1 || slot.occupied != true ||
                    Convert.ToInt32(slot.fields["state"]) != native[part + 4] ||
                    Convert.ToInt32(slot.fields["subid"]) != native[part + 2] ||
                    Convert.ToInt32(slot.fields["health"]) != native[part + 0x29] ||
                    Convert.ToInt32(slot.fields["visible"]) != ((native[part + 0x1a] & 0x80) != 0 ? 1 : 0) ||
                    Convert.ToInt32(slot.fields["x_fixed"]) != native.Word(part + 12) ||
                    Convert.ToInt32(slot.fields["y_fixed"]) != native.Word(part + 10) ||
                    room.GetPackedStorageMetatile(0x44) != native[0xcf44],
                    $"{game}: landing drop initialization/lifetime or tile differs from the native same-visit PART pass.");
                var result = world.Random.CaptureState();
                FailIf(result.Rng1 != native[0xff94] || result.Rng2 != native[0xff95],
                    $"{game}: landing source RNG order differs.");
            });
    }
}

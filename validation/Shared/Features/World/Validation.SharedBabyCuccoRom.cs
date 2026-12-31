namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedBabyCuccoInitializationRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(0, 0x47);
                else root._seasonsGameplay!.DebugTravel(0, 0xb6);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var world = session.Entities;
                var player = root._scene.Player;
                var room = rooms.CurrentRoom;
                world.Clear();
                root._scene.Dialogue.Close();
                rooms.RuntimeState.SetField("wDisabledObjects", 0);
                rooms.RuntimeState.SetField("wScrollMode", 1);
                var position = new Vector2(72, 72);
                player.WarpTo(position + Vector2.Right * 8);
                var seed = world.Random.CaptureState() with { Rng1 = 0xce, Rng2 = 1 };
                world.Random.RestoreState(seed);
                world.ObjectGraphics.ClearResidentHeaders();
                rooms.RuntimeState.SetField("wLoadedObjectGfxIndex", 0);
                var placement = new RoomObjectRecord(rooms.ActiveGroup, room.Id, 0, RoomObjectKind.FixedEnemy,
                    EnemyId.BabyCucco, 0, 0, 1, (int)position.Y, (int)position.X,
                    room.GetPackedPosition(position), 0xff);
                rooms.RuntimeState.SetWramByte(EnemyPlacementMemory.KillableCount, 0);
                foreach (var enemy in world.PlaceEnemies(placement, room, EnemyPlacementContext.Unrestricted))
                    world.AddEntity(enemy);
                var actor = world.Entities<BabyCuccoCharacter>().Single();
                var placed = world.EnemySlots.OccupiedSlots().Single(pair => pair.Entity is BabyCuccoRoomEntity);
                var originalPlacement = SharedNativeEnemyReference(rooms, player, EnemyId.BabyCucco);
                originalPlacement[0xcd00] = 0;
                originalPlacement.GeneratePlacementBuffer();
                originalPlacement.ParseObjectStream([0xf7, (byte)placement.Flags, EnemyId.BabyCucco, 0,
                    (byte)placement.Y, (byte)placement.X, 0xff]);
                int placedAt = 0xd080 + placed.Index * 256;
                FailIf(originalPlacement[placedAt + 1] != EnemyId.BabyCucco ||
                    world.EnemySlots.ReadPublishedEnabled(placed.Entity) != originalPlacement[placedAt],
                    $"{game}: declared Baby Cucco op7 placement must expose the actual checked slot index.");
                var native = new BraceletRom(room, player.PrecisePosition, ObjectDirection.Right, session.Inventory.ActiveRing, game: game);
                native.LoadSave(rooms.SaveData);
                native[0xcd00] = 1;
                native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;
                const int at = 0xd080;
                native[at] = originalPlacement[placedAt]; native[at+1] = EnemyId.BabyCucco;
                native.Word(at + 0x0a, (int)(position.Y * 256));
                native.Word(at + 0x0c, (int)(position.X * 256));
                byte header = EnemyDefinitionDatabase.For(rooms.AssetRoot).GraphicsHeader(EnemyId.BabyCucco);
                int headers = rooms.RuntimeState.FieldAddress("wLoadedObjectGfx");
                int nativeHeaders = ages ? 0xcc08 : 0xcc07;
                for (int offset = -2; offset < 16; offset++)
                {
                    native.SetNativeByte(nativeHeaders + offset, 0);
                    rooms.RuntimeState.SetWramByte(headers + offset, 0);
                }
                FailIf(actor.Visible || actor.Health != 0 || world.Random.Calls != seed.Calls,
                    $"{game}: source physical Baby Cucco state-zero must remain uninitialized until dispatcher visits it.");
                for (int visit = 1; visit <= 2; visit++)
                {
                    native.PublishEnemyTarget();
                    native.AdvanceEnemies(visit);
                    int transfers = 0;
                    using (var pass = world.RunObjectPass(FixedUpdateClock.UpdateDelta, player))
                        while (pass.MoveNext())
                        {
                            FailIf(pass.Current != header, $"{game}: unexpected graphics transfer {pass.Current:x2}.");
                            transfers++;
                        }
                    var rng = world.Random.CaptureState();
                    FailIf(transfers != (visit == 1 ? 1 : 0) || rooms.RuntimeState.ReadWramByte(headers) != header ||
                        native.ReadNativeByte(nativeHeaders) != header ||
                        world.EnemySlots.ReadPublishedEnabled(placed.Entity) != native[at] ||
                        (int)actor.State != native[at+4] || actor.Health != native[at+0x29] ||
                        actor.NativeSpeed != native[at+0x10] || actor.Animation.RemainingUpdates != native[at+0x20] ||
                        actor.Position != new Vector2(native.Word(at+0x0c)/256f, native.Word(at+0x0a)/256f) ||
                        rng.Rng1 != native[0xff94] || rng.Rng2 != native[0xff95] || rng.Calls - seed.Calls != native.RandomCalls,
                        $"{game}: Baby Cucco live visit {visit} differs from clean ROM " +
                        $"(transfers={transfers}, state={actor.State}/{native[at+4]}, health={actor.Health}/{native[at+0x29]}, " +
                        $"speed={actor.NativeSpeed}/{native[at+0x10]}, anim={actor.Animation.RemainingUpdates}/{native[at+0x20]}, calls={rng.Calls-seed.Calls}/{native.RandomCalls}, " +
                        $"header={rooms.RuntimeState.ReadWramByte(headers):x2}/{native.ReadNativeByte(nativeHeaders):x2}/{header:x2}, " +
                        $"pos={actor.Position}/{native.Word(at+0x0c)/256f},{native.Word(at+0x0a)/256f}, " +
                        $"rng={rng.Rng1:x2},{rng.Rng2:x2}/{native[0xff94]:x2},{native[0xff95]:x2}).");
                }
            });
    }
}

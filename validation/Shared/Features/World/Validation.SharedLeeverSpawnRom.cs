namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedLeeverSpawnRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                int group = 0, roomId = ages ? 0x30 : 0x9d;
                if (ages) root.LoadDebugRoom(group, roomId);
                else root._seasonsGameplay!.LoadRoom(roomId, season: 3, group: group);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var room = rooms.CurrentRoom;
                var world = session.Entities;
                var player = root._scene.Player;
                world.Clear();
                world.DisableLinkCollisionsAndMenu();
                player.BeginCutsceneControl();
                player.WarpTo(new(72, 72));
                player.Face(Vector2I.Up);
                var memory = rooms.RuntimeState;
                memory.SetField("wScrollMode", 1);
                memory.SetField("wWarpDestPos", 0x20);
                var seed = world.Random.CaptureState() with { Rng1 = 0x37, Rng2 = 0x0d, Calls = 0 };
                world.Random.RestoreState(seed);
                world.LoadRoom(group, room, EnemyPlacementContext.Warp(0x20));
                var native = SharedNativeEnemyReference(rooms, player, EnemyId.Leever);
                if (ages) native[0xcc05] = 2;
                native[0xcd00] = 1;
                native.SetNativeByte(memory.FieldAddress("wWarpDestPos"), 0x20);
                native.SetNativeByte(memory.FieldAddress("wActiveGroup"), (byte)group);
                native.SetNativeByte(memory.FieldAddress("wActiveRoom"), (byte)roomId);
                native[0xd008] = native[0xd009] = 0; // both fixtures face up.
                int enemyCountAddress = memory.FieldAddress("wNumEnemies");
                native.SetNativeByte(enemyCountAddress, 0);
                for (int address = 0xcec0; address < 0xcee0; address++) native[address] = 0;
                native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;
                native.GeneratePlacementBuffer();
                native.ParseObjectAddress(NativeObjectStreamDatabase.For(rooms.AssetRoot).Root(group, roomId));
                int expectedCount = ages ? 1 : 2;
                var actors = world.Entities<LeeverCharacter>();
                FailIf(actors.Count != expectedCount || world.RoomEnemyCount != expectedCount || native.ReadNativeByte(enemyCountAddress) != expectedCount,
                    $"{game}: native room stream must allocate every supported Leever variant: actors {actors.Count}, world count {world.RoomEnemyCount}, native count {native.ReadNativeByte(enemyCountAddress)}.");
                for (int i = 0; i < expectedCount; i++)
                {
                    int slot = 0xd080 + i * 0x100;
                    FailIf(actors[i].Position != new Vector2(native.Word(slot + 12) / 256f, native.Word(slot + 10) / 256f) ||
                        actors[i].Record.SubId != native[slot + 2] || actors[i].Health != native[slot + 0x29], $"{game}: imported Leever placement, uninitialized HP or subid differs at slot {i}.");
                }
                int headers = ages ? 0xcc08 : 0xcc07;
                byte header = EnemyDefinitionDatabase.For(rooms.AssetRoot).GraphicsHeader(EnemyId.Leever);
                for (int i = 0; i < 16; i++)
                {
                    memory.SetWramByte(headers + i, 0);
                    native.SetNativeByte(headers + i, 0);
                }
                var app = new ApplicationValidationFixture(root);
                int visits = 0;
                app.StepLogicalUpdates(200, Vector2.Zero, batched: batched, afterUpdate: () =>
                {
                    native.AdvanceEnemies(world.FrameCounter);
                    visits++;
                    for (int i = 0; i < expectedCount; i++)
                    {
                        int slot = 0xd080 + i * 0x100;
                        var actor = actors[i];
                        if (actor.Visible)
                        {
                            var physical = TasObjectSlots.Capture(session,player,true).Slots["enemy"][i];
                            FailIf(!physical.fields.TryGetValue("visible_flags",out var draw) || Convert.ToInt32(draw)!=native[slot+0x1a],
                                $"{game}: Leever slot {i}, logical visit {visits}: actual draw flags {draw}/{native[slot+0x1a]}.");
                        }
                        FailIf((int)actor.State != native[slot + 4] || actor.Counter != native[slot + 6] || actor.Health != native[slot + 0x29] ||
                            actor.Position != new Vector2(native.Word(slot + 12) / 256f, native.Word(slot + 10) / 256f) ||
                            actor.Visible != ((native[slot + 0x1a] & 0x80) != 0) ||
                            actor.CollisionEnabled != ((native[slot + 0x24] & 0x80) != 0),
                            $"{game}: Leever slot {i}, logical visit {visits}: state {(int)actor.State}/{native[slot + 4]}, counter {actor.Counter}/{native[slot + 6]}, XY {actor.Position}/{native.Word(slot + 12) / 256f},{native.Word(slot + 10) / 256f}, visible {actor.Visible}/{native[slot + 0x1a]:x2}, collision {actor.CollisionEnabled}/{native[slot + 0x24]:x2}.");
                    }
                    var random = world.Random.CaptureState();
                    FailIf(random.Rng1 != native[0xff94] || random.Rng2 != native[0xff95] || random.Calls != native.RandomCalls,
                        $"{game}: shared Leever RNG differs at logical visit {visits}.");
                });
                FailIf(!Enumerable.Range(0, 8).Any(slot => memory.ReadWramByte(headers + slot * 2) == header) ||
                    !Enumerable.Range(0, 8).Any(slot => native.ReadNativeByte(headers + slot * 2) == header),
                    $"{game}: native Leever state-zero graphics load was not retained.");
            });
    }
}

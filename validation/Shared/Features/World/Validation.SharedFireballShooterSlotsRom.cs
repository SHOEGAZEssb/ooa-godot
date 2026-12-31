namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedFireballShooterSlotsRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                int group = ages ? 5 : 4, room = ages ? 0x22 : 0x35;
                var placementSeed = root._gameplaySession!.Entities.Random.CaptureState();
                if (ages) root.LoadDebugRoom(group, room);
                else root._seasonsGameplay!.LoadRoom(room, 0, group: group);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var link = root._scene.Player;
                link.WarpTo(new(120, 88));
                var native = SharedNativeEnemyReference(session.Rooms, link, EnemyId.FireballShooter);
                if (ages) native[0xcc05] = 2;
                // Ages $5:$22 contains four random placed Ropes after the scanner.
                // Replay the real placement buffer from the pre-load RNG, rather than inventing occupied pages.
                native[0xff94] = placementSeed.Rng1; native[0xff95] = placementSeed.Rng2;
                native.GeneratePlacementBuffer();
                native.ParseObjectAddress(NativeObjectStreamDatabase.For(session.Rooms.AssetRoot).Root(group, room));
                native[0xcd00] = 1;
                FailIf(native.ReadNativeByte(session.Rooms.RuntimeState.FieldAddress("wNumEnemies")) != world.RoomEnemyCount, $"{game}: parsed counted enemies differ before the uncounted scanner dispatch.");
                void Check(int visit)
                {
                    var all = TasObjectSlots.Capture(session, link, true).Slots["enemy"];
                    for (int slot = 0; slot < 16; slot++)
                    {
                        int at = 0xd080 + slot * 256;
                        bool real = native[at] != 0 && native[at+1] == EnemyId.FireballShooter;
                        var shooter = world.EnemySlots.Resolve(slot) as FireballShooterRoomEntity;
                        FailIf(real != (shooter is not null), $"{game}: shooter slot {slot} lifecycle differs at {visit}.");
                        if (shooter is null) continue;
                        var sampled = all[slot];
                        foreach (var (name,offset) in new (string,int)[] { ("enabled",0),("id",1),("subid",2),("state",4) })
                            FailIf(!sampled.fields.TryGetValue(name,out var value) || Convert.ToInt32(value) != native[at+offset],
                                $"{game}: shooter slot {slot} {name} differs at {visit}.");
                        FailIf(Convert.ToInt32(sampled.fields["y_fixed"]) != native.Word(at+10),
                            $"{game}: shooter slot {slot} Y differs at {visit}.");
                        if ((shooter.SubId & 0x80) == 0) continue;
                        FailIf(Convert.ToInt32(sampled.fields["x_fixed"]) != native.Word(at+12) ||
                            Convert.ToInt32(sampled.fields["var03"]) != native[at+3] ||
                            shooter.State == 9 && Convert.ToInt32(sampled.fields["counter1"]) != native[at+6],
                            $"{game}: shooter slot {slot} center/timing/cooldown differs at {visit}.");
                    }
                }
                var app = new ApplicationValidationFixture(root);
                Check(0);
                for (int i = 1; i <= 5; i++)
                {
                    var rng = world.Random.CaptureState();
                    native[0xff94] = rng.Rng1; native[0xff95] = rng.Rng2;
                    native[0xd00b] = (byte)link.Position.Y; native[0xd00d] = (byte)link.Position.X;
                    app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                    native.AdvanceEnemies(world.FrameCounter);
                    Check(i);
                }
                FailIf(world.Entities<FireballShooterRoomEntity>().Count != (ages ? 4 : 2),
                    $"{game}: real scanner must allocate all physical children.");
            });
    }
}

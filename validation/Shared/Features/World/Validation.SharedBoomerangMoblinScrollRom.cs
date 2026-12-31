namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedBoomerangMoblinScrollRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(4, 0x16);
                else root._seasonsGameplay!.DebugTravel(4, 0x15);
                world.Clear();
                player.WarpTo(new(72, 72));
                var direction = ages ? Vector2I.Right : Vector2I.Left;
                int destination = ages ? 0x17 : 0x14;
                session.Transitions.BeginValidationScroll(player, direction, destination);
                var moblins = world.EnemySlots.OccupiedSlots()
                    .Where(pair => pair.Entity.Node is BoomerangMoblinCharacter).ToArray();
                FailIf(rooms.CurrentRoom.Id != destination || moblins.Length != (ages ? 2 : 3) ||
                    moblins.Any(pair => pair.Entity.Node is BoomerangMoblinCharacter actor &&
                        (!actor.InitializationPending || actor.Visible || actor.Health!=0 || actor.NativeStandardRandom is not null)),
                    $"{game}: imported incoming Moblins must still be pending before the initial scroll visit.");

                var native = SharedNativeEnemyReference(rooms, player, EnemyId.BoomerangMoblin);
                native.BeginScroll();
                var seed = world.Random.CaptureState();
                native[0xff94] = seed.Rng1;
                native[0xff95] = seed.Rng2;
                foreach (var (actor, slot) in moblins)
                {
                    var moblin = (BoomerangMoblinCharacter)actor.Node;
                    int address = 0xd080 + 0x100 * slot;
                    native[address] = 1;
                    native[address + 1] = EnemyId.BoomerangMoblin;
                    native.Word(address + 0x0c, (int)(moblin.Position.X * 256));
                    native.Word(address + 0x0a, (int)(moblin.Position.Y * 256));
                }
                var fixture = new ApplicationValidationFixture(root);
                fixture.StepLogicalUpdates(3, Vector2.Zero, batched: batched, afterUpdate: () =>
                {
                    native.AdvanceEnemies(world.FrameCounter);
                    foreach (var (actor, slot) in moblins)
                    {
                        var moblin = (BoomerangMoblinCharacter)actor.Node;
                        int address = 0xd080 + 0x100 * slot;
                        var physical = TasObjectSlots.Capture(session,player,true).Slots["enemy"][slot];
                        foreach(var (field,offset) in new (string,int)[]
                        {
                            ("collision_radius_y",0x26),("collision_radius_x",0x27),("damage",0x28),("collision_type",0x24),
                            ("state",4),("counter1",6),("angle",9),("speed",0x10)
                        })
                            FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value)!=native[address+offset],
                                $"{game}: actual incoming Moblin {field} differs.");
                        FailIf(moblin.InitializationPending || !moblin.Visible ||
                            moblin.Health!=native[address+0x29] || moblin.NativeStandardRandom!=native[address+0x3d] ||
                            (int)moblin.State != native[address + 4] ||
                            SomariaPrivate<int>(moblin, "_counter") != native[address + 6] ||
                            SomariaPrivate<int>(moblin, "_angle") != native[address + 9] ||
                            moblin.Position != new Vector2(native.Word(address + 0x0c), native.Word(address + 0x0a)) / 256,
                            $"{game}: scroll state-zero dispatch must initialize each Moblin without moving it.");
                    }
                    var rng = world.Random.CaptureState();
                    FailIf(rng.Rng1 != native[0xff94] || rng.Rng2 != native[0xff95] ||
                        rng.Calls - seed.Calls != native.RandomCalls,
                        $"{game}: later scroll visits must not repeat Moblin route draws.");
                });
            });
    }
}

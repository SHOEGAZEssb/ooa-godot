namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateLinkOnlyEnemyTargetsRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                var s = root._gameplaySession!;
                var world = s.Entities;
                var player = root._scene.Player;
                var rooms = s.Rooms;
                if (game == OracleGame.Ages) root.LoadDebugRoom(0, 0x98);
                else root._seasonsGameplay!.DebugTravel(0, 0xc9);
                Vector2 rider = new(80, 40), mount = new(112, 72), scent = new(48, 72);

                void StageTargets(BraceletRom native, bool mounted)
                {
                    var memory = rooms.RuntimeState;
                    native.SetNativeByte(memory.FieldAddress("wLinkObjectIndex"), mounted ? (byte)0xd1 : (byte)0xd0);
                    native.SetNativeByte(memory.FieldAddress("wScentSeedActive"), 1);
                    native.Word(0xd00a, (int)rider.Y * 256);
                    native.Word(0xd00c, (int)rider.X * 256);
                    native.Word(0xd10a, (int)mount.Y * 256);
                    native.Word(0xd10c, (int)mount.X * 256);
                    int scentY = game == OracleGame.Ages ? 0xffb2 : 0xffb0;
                    native.SetNativeByte(scentY, (byte)scent.Y);
                    native.SetNativeByte(scentY + 1, (byte)scent.X);
                    native.PublishEnemyTarget();
                }

                foreach (bool mounted in new[] { false, true })
                {
                    world.Clear();
                    player.WarpTo(rider);
                    var native = SharedNativeEnemyReference(rooms, player, EnemyId.Beamos);
                    native[0xcd00] = 1;
                    native[0xd080] = 1; native[0xd081] = EnemyId.Beamos;
                    native.Word(0xd08a, 72 * 256); native.Word(0xd08c, 80 * 256);
                    var seed = world.Random.CaptureState();
                    native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;
                    FailIf(!world.TrySpawnDebugEnemy(EnemyId.Beamos, 0, new(80,72), out string error), error);
                    var adapter = world.EntityAdapters<BeamosRoomEntity>().Single();
                    var eye = (BeamosCharacter)adapter.Node;
                    StageTargets(native, mounted);
                    int visits = 0;
                    do
                    {
                        visits++;
                        adapter.UpdateFrame(new RoomEntityFrame(player, visits, false,
                            ScentSeedTarget: scent, EnemyTarget: scent, LinkTarget: mounted ? mount : rider), []);
                        native.AdvanceEnemies(visits);
                        FailIf(eye.State != native[0xd084] || eye.Angle != native[0xd089] ||
                            eye.Counter != native[0xd086] || eye.Cooldown != native[0xd087],
                            $"{game} Beamos mounted={mounted} visit {visits}: target-dependent charge differs.");
                    } while (eye.State != 9 && visits < 180);
                    FailIf(eye.State != 9, $"{game} Beamos did not enter the native target-dependent charge.");
                }
            });
        WithGameplayCheckpoint(OracleGame.Seasons, (root, _) =>
        {
            var s = root._seasonsGameplay!;
            var world = s.Entities;
            const int slot = 0xd080;
            foreach (int variant in new[] { 0, 1, 2, 3 })
            {
                s.DebugTravel(4, 0x5f);
                world.Clear();
                Vector2 rider = new(120, 144), target = new(184, 64), scent = new(40, 64);
                s.Link.WarpTo(rider);
                var parent = new GohmaCharacter(new(120, 64), world, s.Room,
                    new DancingDragonData(s.Rooms.AssetRoot));
                parent.OnClawDestroyed(); parent.Children = 1;
                var child = new GohmaGelCharacter(parent, world, s.Room, variant);
                var adapter = new GohmaGelRoomEntity(child, variant, world);
                world.EnemySlots.Bind(adapter, 0); world.AddEntity(adapter);
                var native = SharedNativeEnemyReference(s.Rooms, s.Link, SeasonsEnemyId.GohmaGel);
                native.LoadDungeon(4); native[0xcd00] = 1;
                native[slot] = 1; native[slot + 1] = SeasonsEnemyId.GohmaGel;
                native[slot + 2] = (byte)variant;
                native.Word(slot + 10, 64 * 256); native.Word(slot + 12, 120 * 256);
                native.Word(slot + 0x16, 0xd580); native[0xd5b2] = 1;
                var seed = world.Random.CaptureState();
                native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;
                native.SetNativeByte(s.Rooms.RuntimeState.FieldAddress("wLinkObjectIndex"), 0xd1);
                native.SetNativeByte(s.Rooms.RuntimeState.FieldAddress("wScentSeedActive"), 1);
                native.Word(0xd10a, (int)target.Y * 256); native.Word(0xd10c, (int)target.X * 256);
                native.SetNativeByte(0xffb0, (byte)scent.Y); native.SetNativeByte(0xffb1, (byte)scent.X);
                native.PublishEnemyTarget();
                for (int visit = 1; visit <= 130; visit++)
                {
                    adapter.UpdateFrame(new RoomEntityFrame(s.Link, visit, false,
                        ScentSeedTarget: scent, EnemyTarget: scent, LinkTarget: target), []);
                    native.AdvanceEnemies(visit);
                    FailIf(child.NativeState != native[slot + 4] || child.NativeAngle != native[slot + 9] ||
                        child.NativeCounter1 != native[slot + 6] ||
                        child.Position != new Vector2(native.Word(slot + 12), native.Word(slot + 10)) / 256,
                        $"Gohma gel variant {variant} visit {visit}: native target-dependent dispatch differs.");
                }
                parent.Free();
            }
        });
    }
}

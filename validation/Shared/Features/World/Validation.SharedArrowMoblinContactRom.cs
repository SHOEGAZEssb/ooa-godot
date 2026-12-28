namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedStalfosBodyContactRom() => CompareSharedEnemyBodyContactRom(EnemyId.Stalfos);
    [Godot.IgnoreMember]
    private void ValidateSharedArrowMoblinContactRom()
    {
        CompareSharedEnemyBodyContactRom(EnemyId.ArrowMoblin);
        // The shared contact path is exercised by Moblins in both games.
        // Arrow Darknut presently has an imported standalone owner only in Ages.
        CompareSharedEnemyBodyContactRom(EnemyId.ArrowDarknut, OracleGame.Ages);
    }
    [Godot.IgnoreMember]
    private void ValidateSharedArrowMoblinScentHoleRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(4, 0x70);
                else root._seasonsGameplay!.DebugTravel(4, 0x38);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var room = rooms.CurrentRoom;
                var player = root._scene.Player;
                var tiles = TilePropertyDatabase.For(rooms.AssetRoot);
                byte floor = (byte)Enumerable.Range(0, 256).First(tile => room.GetCollision((byte)tile) == 0 &&
                    tiles.Type(room.ActiveCollisions, (byte)tile) == TerrainType.Normal &&
                    tiles.Hazard(room.ActiveCollisions, (byte)tile) == HazardType.None);
                byte hole = (byte)Enumerable.Range(0, 256).First(tile => room.GetCollision((byte)tile) is 0x10 or 0x1f &&
                    tiles.Hazard(room.ActiveCollisions, (byte)tile) == HazardType.Hole);
                // The original terrain table supplies the floor and hole. Both
                // implementations receive the same approach and live scent point.
                for (int y = 2; y <= 6; y++)
                for (int x = 2; x <= 8; x++)
                    room.SetPositionTileAndCollision(new(x * 16 + 8, y * 16 + 8), x == 5 ? hole : floor, x == 5 ? room.GetCollision(hole) : (byte)0, 0);
                player.WarpTo(new(40, 40));
                foreach (int id in ages ? new[] { EnemyId.ArrowMoblin, EnemyId.ArrowShroudedStalfos } : new[] { EnemyId.ArrowMoblin })
                {
                    world.Clear();
                    var at = new Vector2(112, 72);
                    var scent = new Vector2(56, 72);
                    var native = SharedNativeEnemyReference(rooms, player, id);
                    native.LoadNativeRoomCollisions(room);
                    const int slot = 0xd080;
                    native[0xcd00] = native[0xcdd1] = 1;
                    native[slot] = 1; native[slot + 1] = (byte)id;
                    native.Word(slot + 10, (int)at.Y * 256);
                    native.Word(slot + 12, (int)at.X * 256);
                    var rng = world.Random.CaptureState();
                    native[0xff94] = rng.Rng1; native[0xff95] = rng.Rng2;
                    FailIf(!world.TrySpawnEnemy(id, 0, at, "native scent approach fixture", out var error), error);
                    var adapter = (ArrowMoblinRoomEntity)world.EnemySlots.Resolve(0)!;
                    var actor = (ArrowMoblinCharacter)adapter.Node;
                    var spawns = new List<RoomEntitySpawn>();
                    bool entered = false, deleted = false;
                    for (int tick = 0; tick < 240; tick++)
                    {
                        if (tick != 0)
                        {
                            native[ages ? 0xccd9 : 0xccf0] = 1;
                            int scentAddress = ages ? 0xffb2 : 0xffb0;
                            native[scentAddress] = (byte)scent.Y; native[scentAddress + 1] = (byte)scent.X;
                        }
                        adapter.UpdateFrame(new(player, tick, false, tick == 0 ? null : scent), spawns);
                        native.AdvanceEnemies(tick);
                        deleted = native[slot] == 0;
                        string label = $"{game} ENEMY${id:x2} scent update {tick}";
                        FailIf(actor.IsDead != deleted, label + ": hazard retirement differs.");
                        if (deleted) break;
                        bool nativeHole = (native[slot + 0x3f] & 2) != 0;
                        entered |= nativeHole;
                        FailIf(actor.Position != new Vector2(native.Word(slot + 12), native.Word(slot + 10)) / 256 ||
                            (int)actor.State != native[slot + 4] || actor.IsFallingIntoHole != nativeHole ||
                            (nativeHole ? actor.NativeHoleFallCounter : actor.Counter) != native[slot + 6],
                            label + $": native motion/state/hole timer differs: {actor.Position}/{native.Word(slot + 12)/256f},{native.Word(slot + 10)/256f}, state {actor.State}/{native[slot+4]}, hole {actor.IsFallingIntoHole}/{nativeHole}.");
                    }
                    FailIf(!entered || !deleted, $"{game} ENEMY${id:x2}: native scent route must enter and retire in the hole.");
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedWhispBodyContactRom() => CompareSharedEnemyBodyContactRom(EnemyId.Whisp);
    [Godot.IgnoreMember]
    private void ValidateSharedRopeBodyContactRom() => CompareSharedEnemyBodyContactRom(EnemyId.Rope);
    [Godot.IgnoreMember]
    private void ValidateSharedLeeverBodyContactRom() => CompareSharedEnemyBodyContactRom(EnemyId.Leever);
    [Godot.IgnoreMember]
    private void ValidateSharedHardhatBodyContactRom()
    {
        CompareSharedEnemyBodyContactRom(EnemyId.HardhatBeetle);
        CompareSharedEnemyBodyContactRom(AgesEnemyId.HarmlessHardhatBeetle, OracleGame.Ages);
    }
    [Godot.IgnoreMember]
    private void ValidateSharedSpikedBeetleBodyContactRom() => CompareSharedEnemyBodyContactRom(EnemyId.SpikedBeetle);
    [Godot.IgnoreMember]
    private void ValidateSharedSwordEnemyContactRom()
    {
        CompareSharedEnemyBodyContactRom(EnemyId.SwordDarknut, OracleGame.Ages);
        foreach (int id in new[] { EnemyId.SwordShroudedStalfos, EnemyId.SwordMaskedMoblin })
            CompareSharedEnemyBodyContactRom(id);
    }

    private void CompareSharedEnemyBodyContactRom(int enemyId, OracleGame? selectedGame = null)
    {
        foreach (var game in selectedGame is { } selected ? new[] { selected } : new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(4, 0x70);
                else root._seasonsGameplay!.DebugTravel(4, 0x38);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var room = rooms.CurrentRoom;
                var player = root._scene.Player;
                world.Clear(); player.ClearNativeItemParents();
                player.Inventory.EquipA(0); player.Inventory.EquipB(0);
                for (int y = 2; y <= 6; y++)
                for (int x = 2; x <= 8; x++)
                    room.SetPositionTileAndCollision(new(x * 16 + 8, y * 16 + 8), 0xa0, 0, 0);
                player.WarpTo(new(40, 72)); player.Face(Vector2I.Right);
                var native = SharedNativeEnemyReference(rooms, player, enemyId);
                native[0xcbca] = 0;
                native[0xcd00] = native[0xcdd1] = 1;
                native[0xd008] = ObjectDirection.Right;
                native.InitializeWalkingAnimation();
                native.SetNativeByte(ages ? 0xcc1b : 0xcc1a, 0x1a);
                var at = new Vector2(80, 72);
                FailIf(!world.TrySpawnEnemy(enemyId, 0, at, "native body contact fixture", out var error), error);
                var actor = world.Entities<EnemyCharacter>().Single();
                (int State, int Counter) Motion() => actor switch
                {
                    ArrowMoblinCharacter moblin => ((int)moblin.State, moblin.Counter),
                    StalfosCharacter stalfos => ((int)stalfos.State, stalfos.Counter1),
                    RopeCharacter rope => ((int)rope.State, rope.Counter),
                    LeeverCharacter leever => ((int)leever.State, leever.Counter),
                    HardhatBeetleCharacter beetle => (beetle.Initialized ? 8 : 0, 0),
                    SpikedBeetleCharacter spiked => ((int)spiked.State, spiked.Counter1),
                    WhispCharacter whisp => (whisp.TransformationState, whisp.Counter1),
                    SwordEnemyCharacter sword => ((int)sword.State, sword.Counter1),
                    _ => throw new InvalidOperationException("Unsupported body contact fixture.")
                };
                const int slot = 0xd080;
                native[slot] = 1; native[slot+1] = (byte)enemyId;
                native.Word(slot+10, (int)at.Y*256); native.Word(slot+12, (int)at.X*256);
                var rng = world.Random.CaptureState();
                native[0xff94] = rng.Rng1; native[0xff95] = rng.Rng2;
                var app = new ApplicationValidationFixture(root);
                if (enemyId == EnemyId.Leever)
                {
                    world.DisableLinkCollisionsAndMenu();
                    native.SetNativeByte(rooms.RuntimeState.FieldAddress("wDisableLinkCollisionsAndMenu"), 1);
                }
                app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                native.UpdateCombatFrame(world.FrameCounter, 0);
                if (enemyId == EnemyId.Rope)
                {
                    app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                    native.UpdateCombatFrame(world.FrameCounter, 0);
                }
                if (enemyId == EnemyId.Leever)
                {
                    for (int visit = 0; visit < 200 && !actor.CollisionEnabled; visit++)
                    {
                        app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                        native.UpdateCombatFrame(world.FrameCounter, 0);
                    }
                    FailIf(!actor.CollisionEnabled || native[slot + 4] != 0x0a,
                        $"{game}: native Leever must have surfaced before bodily contact.");
                    world.EnableLinkCollisionsAndMenu();
                    native.SetNativeByte(rooms.RuntimeState.FieldAddress("wDisableLinkCollisionsAndMenu"), 0);
                }
                // Stage only the contact position after native state zero;
                // subsequent object walks and body collision are ordinary.
                Vector2 contact = actor.Position + Vector2.Up * 8;
                player.WarpTo(contact); player.Face(Vector2I.Right);
                native.Word(0xd00a, (int)(contact.Y*256));
                native.Word(0xd00c, (int)(contact.X*256));
                bool hit = false, consumed = false;
                int hpAddress = ages ? 0xc6aa : 0xc6a2;
                for (int update = 0; update < 5 && !consumed; update++)
                {
                    app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                    native.UpdateCombatFrame(world.FrameCounter, 0);
                    bool pending = (native[slot+0x2a] & 0x80) != 0;
                    FailIf(actor.NativeHitPending != pending || actor.Health != native[slot+0x29] ||
                        Motion().State != native[slot+4] || Motion().Counter != native[slot+6] ||
                        actor.Position != new Vector2(native.Word(slot+12)/256f, native.Word(slot+10)/256f) ||
                        player.HealthQuarters != native.ReadNativeByte(hpAddress),
                        $"{game}: enemy ${enemyId:x2} body contact update {update}: hit {actor.NativeHitPending}/{pending}, " +
                        $"counter {Motion().Counter}/{native[slot+6]}, HP {player.HealthQuarters}/{native.ReadNativeByte(hpAddress)}.");
                    if (ages && enemyId == AgesEnemyId.HarmlessHardhatBeetle)
                        FailIf(player.InvincibilityFrames != unchecked((sbyte)native[0xd02b]) ||
                            player.KnockbackFrames != native[0xd02d] || actor.InvincibilityCounter != unchecked((sbyte)native[slot+0x2b]) ||
                            actor.KnockbackCounter != native[slot+0x2d],
                            "Harmless Hardhat contact must retain the original recoil and JUST_HIT without enemy damage.");
                    consumed = hit && !pending; hit |= pending;
                }
                FailIf(!hit || !consumed, $"{game}: native enemy ${enemyId:x2} contact must publish and consume JUST_HIT.");
            });
    }
}

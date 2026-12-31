namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedKeeseSwordRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                if (game == OracleGame.Ages) root.LoadDebugRoom(4, 0x70);
                else root._seasonsGameplay!.DebugTravel(4, 0x34);
                world.Clear();
                player.ClearNativeItemParents();
                var room = rooms.CurrentRoom;
                // flat declared fixture separates collision phase from terrain hazards.
                for (int y = 2; y <= 6; y++)
                for (int x = 2; x <= 8; x++)
                    room.SetPositionTileAndCollision(new(x * 16 + 8, y * 16 + 8), 0xa0, 0, 0);
                player.WarpTo(new(72, 72));
                player.Face(Vector2I.Right);
                player.Inventory.GiveTreasure(TreasureId.Sword, 1);
                player.Inventory.EquipA(TreasureId.None);
                player.Inventory.EquipB(TreasureId.Sword);
                const int slot = 0xd080, id = EnemyId.Keese;
                var keese = new KeeseCharacter();
                var definitions = KeeseDatabase.For(rooms.AssetRoot);
                FailIf(!definitions.TryGetDefinition(default(RoomObjectRecord) with { Id = id }, out var definition),
                    $"{game}: native Keese definition missing.");
                keese.Initialize(definition, room, new(92, 72), world.Random);
                var source = new EnemyHandlerRegistry(rooms.AssetRoot).ResolveHandler(id, 0, "keese.s").CombatSource(0, 0, "keese.s");
                var adapter = new KeeseRoomEntity(keese, source, world, session.Sound.PlaySound);
                world.EnemySlots.Bind(adapter, 0);
                world.AddEntity(adapter);
                var random = world.Random.CaptureState();
                var native = SharedNativeEnemyReference(rooms, player, id);
                native[0xcbca] = 0;
                native[0xff94] = random.Rng1;
                native[0xff95] = random.Rng2;
                native[0xcd00] = native[0xcdd1] = 1;
                native[0xd008] = ObjectDirection.Right;
                native.InitializeWalkingAnimation();
                native.SetNativeByte(game == OracleGame.Ages ? 0xcc1b : 0xcc1a, 0x1a); // resident sword graphics
                native[slot] = 1;
                native[slot + 1] = id;
                native.Word(slot + 0x0c, 92 * 256);
                native.Word(slot + 0x0a, 72 * 256);
                FailIf(keese.Health != native[slot + 0x29] || keese.Health != 0 || !keese.InitializationPending,
                    $"{game}: a newly allocated Keese must have zero health until native state zero runs.");
                var app = new ApplicationValidationFixture(root);
                app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                native.AdvanceEnemies(world.FrameCounter);
                var initializedSeed = world.Random.CaptureState();
                FailIf(keese.InitializationPending || keese.Health != native[slot + 0x29] || keese.Health == 0 ||
                    keese.NativeStandardRandom != native[slot + 0x3d] ||
                    initializedSeed.Rng1 != native[0xff94] || initializedSeed.Rng2 != native[0xff95],
                    $"{game}: Keese state zero must load native health and consume the shared scent RNG draw exactly once.");
                // Wait for state $09 so the collision must occur after the moving
                // handler (including its original RNG draw), not just after idle.
                for (int i = 0; i < definitions.KeeseState.InitialRestFrames; i++)
                {
                    app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                    native.AdvanceEnemies(world.FrameCounter);
                }
                FailIf(keese.State != KeeseState.Moving || native[slot + 4] != 9,
                    $"{game}: expected a moving Keese before the attack.");
                // one normal sword strike is lethal, so recoil and retirement
                // can be compared without introducing a second action.
                keese.Health = native[slot + 0x29] = 1;
                int update = 0;
                bool hit = false, recoiled = false, retired = false;
                void Compare()
                {
                    native.UpdateCombatFrame(world.FrameCounter, ++update == 1 ? 2 : 0);
                    retired = native[slot] == 0;
                    FailIf((world.EnemySlots.At(0)?.Node != keese) != retired,
                        $"{game} update {update}: sword death must retire on the native slot visit.");
                    if (retired) return;
                    var captured = TasObjectSlots.Capture(session,player,true).Slots["enemy"][0];
                    FailIf(captured.fields["collision_type"] is not int collisionType || collisionType != native[slot+0x24],
                        $"{game} update {update}: full collision identity and lethal bit-clear must match the native byte.");
                    FailIf(!captured.fields.TryGetValue("oam_flags_backup", out var backup) || Convert.ToInt32(backup) != native[slot + 0x1b] ||
                        !captured.fields.TryGetValue("oam_flags", out var palette) || Convert.ToInt32(palette) != native[slot + 0x1c] ||
                        keese.CurrentDrawTexture != (native[slot + 0x1c] == native[slot + 0x1b] ? keese.Animation.CurrentTexture : keese.Animation.DamageTexture),
                        $"{game} update {update}: actual sword damage draw palette differs from native: backup {backup}/{native[slot+0x1b]}, palette {keese.NativeDrawPalette}/{native[slot+0x1c]}, frame {world.FrameCounter}, invincibility {keese.InvincibilityCounter}/{(sbyte)native[slot+0x2b]}, hit {keese.NativeHitPending}/{(native[slot+0x2a]&0x80)!=0}.");
                    var rng = world.Random.CaptureState();
                    FailIf(rng.Rng1 != native[0xff94] || rng.Rng2 != native[0xff95],
                        $"{game} update {update}: moving/recoiling Keese RNG diverged.");
                    bool justHit = (native[slot + 0x2a] & 0x80) != 0;
                    int recoil = native[slot + 0x2d];
                    hit |= justHit;
                    recoiled |= hit && !justHit && recoil > 0;
                    FailIf(keese.Health != native[slot + 0x29] || keese.NativeHitPending != justHit ||
                        keese.InvincibilityCounter != (sbyte)native[slot + 0x2b] || keese.KnockbackCounter != recoil ||
                        keese.Position != new Vector2(native.Word(slot + 0x0c), native.Word(slot + 0x0a)) / 256,
                        $"{game} update {update}: enemy movement, JUST_HIT or sword recoil diverged. HP {keese.Health}/{native[slot+0x29]}, HIT {keese.NativeHitPending}/{justHit}, invincibility {keese.InvincibilityCounter}/{(sbyte)native[slot+0x2b]}, recoil {keese.KnockbackCounter}/{recoil}, clone pos {keese.Position} versus native {native.Word(slot+0x0c)/256f},{native.Word(slot+0x0a)/256f}, sword active {player.IsAttacking}/{native[0xd600]}, sword pos {native.Word(0xd60c)/256f},{native.Word(0xd60a)/256f}.");
                }
                app.StepLogicalUpdates(1, Vector2.Zero, ["item"], ["item"], batched, Compare);
                for (int i = 0; i < 80 && !retired; i++)
                    app.StepLogicalUpdates(1, Vector2.Zero, batched: batched, afterUpdate: Compare);
                FailIf(!hit || !recoiled || !retired,
                    $"{game}: a real sword hit must publish JUST_HIT, recoil, and delete (hit={hit}, recoil={recoiled}, deleted={retired}).");
            });
        CheckSharedKeeseSeedStatusRom();
    }

    private void CheckSharedKeeseSeedStatusRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (int subId in new[] { 0, 1 })
        foreach (bool emberHit in new[] { true, false })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(4, 0x70);
                else root._seasonsGameplay!.DebugTravel(4, 0x34);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var link = root._scene.Player;
                var room = rooms.CurrentRoom;
                world.Clear(); root._scene.Dialogue.Close();
                world.DisableLinkCollisionsAndMenu(); link.BeginCutsceneControl();
                for (int y = 0; y < room.HeightInTiles; y++)
                for (int x = 0; x < room.WidthInTiles; x++)
                    room.SetPositionTileAndCollision(new(x * 16 + 8, y * 16 + 8), ages ? (byte)0xa0 : (byte)0x04, 0, 0);
                link.WarpTo(new(120, 112)); link.Inventory.EquipA(0); link.Inventory.EquipB(0);
                var origin = new Vector2(64, 56);
                var rng = world.Random.CaptureState();
                FailIf(!world.TrySpawnDebugEnemy(EnemyId.Keese, subId, origin, out var error), error);
                var actor = world.Entities<KeeseCharacter>().Single();
                var adapter = world.EntityAdapters<KeeseRoomEntity>().Single();
                var native = SharedNativeEnemyReference(rooms, link, EnemyId.Keese);
                const int enemy = 0xd080, flame = 0xd0c0;
                native[enemy] = 1; native[enemy + 1] = EnemyId.Keese; native[enemy + 2] = (byte)subId;
                native.Word(enemy + 10, (int)origin.Y * 256); native.Word(enemy + 12, (int)origin.X * 256);
                native[0xff94] = rng.Rng1; native[0xff95] = rng.Rng2; native[0xcd00] = 1;
                var app = new ApplicationValidationFixture(root);
                void Advance() => app.Step(1, Vector2.Zero, batched: batched, afterUpdate: () =>
                {
                    native.AdvanceEnemies(world.FrameCounter); native.AdvanceParts();
                });
                Advance();
                FailIf(actor.InitializationPending || actor.Position != new Vector2(native.Word(enemy + 12), native.Word(enemy + 10)) / 256 ||
                    actor.ZFixed != unchecked((short)native.Word(enemy + 14)), $"{game}: Keese must initialize from its source before a seed hit.");
                int seedId = emberHit ? ItemId.EmberSeed : ItemId.PegasusSeed;
                FailIf(!new SeedSatchelDatabase(rooms.AssetRoot).TryGet(seedId, out var seed), "Missing native seed.");
                int collision = seed.Collision & ObjectCollisionFlags.TypeMask;
                int damage = -unchecked((sbyte)seed.Damage);
                var radius = new Vector2(seed.CollisionRadiusX, seed.CollisionRadiusY);
                native[0xcbca] = 0;
                native.CheckDeclaredItemCollision(collision, damage, actor.Position, -2, (byte)seed.CollisionRadiusX, (byte)seedId);
                var requests = new List<RoomEntitySpawn>();
                var response = adapter.ApplySeedCollision(new Rect2(actor.Position - radius, radius * 2),
                    actor.Position, seed, collision, requests);
                FailIf(!response.Contact || !response.DisableCollision || response.Effect != SeedHitResult.Activate ||
                    requests.Count != (emberHit ? 1 : 0) || emberHit && requests[0] is not BurningEnemySpawn,
                    $"{game}: native Keese seed must publish the original response and flame only on Ember.");
                foreach (var request in requests) FailIf(!world.TryCreatePart(request), "Expected native flame slot.");
                string context = $"{game} Keese {subId:x2} seed {seedId:x2}";
                void Compare(int visit)
                {
                    bool alive = native[enemy] != 0;
                    FailIf(alive != (world.EnemySlots.Resolve(0) is KeeseRoomEntity) ||
                        (native[flame] != 0 && native[flame + 1] == 0x12) != world.Entities<BurningEnemyPart>().Any(),
                        $"{context}: visit {visit} physical enemy/flame lifetime differs.");
                    if (!alive) return;
                    var captured = TasObjectSlots.Capture(session, link, true).Slots["enemy"][0];
                    FailIf(!captured.fields.TryGetValue("stun_counter", out var value) || value is not int observed ||
                        observed != native[enemy + 0x2e] || actor.Health != native[enemy + 0x29] ||
                        actor.NativeHitPending != ((native[enemy + 0x2a] & 0x80) != 0) ||
                        unchecked((byte)actor.InvincibilityCounter) != native[enemy + 0x2b] ||
                        actor.NativeCollisionEnabled != ((native[enemy + 0x24] & 0x80) != 0) ||
                        actor.ZFixed != unchecked((short)native.Word(enemy + 14)) ||
                        actor.Position != new Vector2(native.Word(enemy + 12), native.Word(enemy + 10)) / 256,
                        $"{context}: visit {visit} stun {actor.StunCounter}/{native[enemy + 0x2e]}, invulnerability {actor.InvincibilityCounter}/{(sbyte)native[enemy + 0x2b]}, Z {actor.ZFixed}/{(short)native.Word(enemy + 14)}, HP {actor.Health}/{native[enemy + 0x29]}.");
                    if (actor.StunCounter != 0)
                        FailIf(actor.SpeedZ != unchecked((short)native.Word(enemy + 0x14)),
                            $"{context}: visit {visit} native stun bounce velocity differs.");
                }
                FailIf(native[enemy + 0x2e] != (emberHit ? 90 : 240),
                    $"{context}: original collision must publish the actual nonzero stun duration.");
                Compare(0);
                native[0xcbca] = 1;
                for (int visit = 1; visit <= (emberHit ? 100 : 480); visit++)
                {
                    Advance(); Compare(visit);
                    if (native[enemy] == 0 || !emberHit && native[enemy + 0x2e] == 0) break;
                }
                FailIf(emberHit ? native[enemy] != 0 : native[enemy] == 0 || native[enemy + 0x2e] != 0,
                    $"{context}: original burn must retire or Pegasus must complete its stun.");
                world.EnableLinkCollisionsAndMenu(); link.EndCutsceneControl();
            });
    }
}

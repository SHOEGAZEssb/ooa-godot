namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedWaterTektiteSwordRom() => ValidateSharedTektiteSwordLifecycle(water: true);

    [Godot.IgnoreMember]
    private void ValidateSharedLandTektiteSwordRom() => ValidateSharedTektiteSwordLifecycle(water: false);

    [Godot.IgnoreMember]
    private void ValidateSharedLandTektiteWallRecoilRom()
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
                var room = rooms.CurrentRoom;
                byte dryFloor = game == OracleGame.Ages ? (byte)0x3a : (byte)0x04;
                for (int y = 88; y <= 120; y += 16)
                for (int x = 56; x <= 104; x += 16)
                    room.SetPositionTileAndCollision(new(x, y), dryFloor, (byte)(y == 120 ? 0x0f : 0), 0);
                // Native trace: a south wall blocks Y; the -$c3 X velocity
                // stays within the same high byte and has low byte $3d.
                Vector2 start = new Vector2(20188, 27258) / 256;
                Vector2 source = new(102, 60);
                var enemy = new TektiteCharacter();
                try
                {
                    var definition = EnemyDefinitionDatabase.For(rooms.AssetRoot).Get(EnemyId.Tektite, 1);
                    enemy.Initialize(definition, room, start, world.Random, session.Sound.PlaySound);
                    var native = SharedNativeEnemyReference(rooms, player, EnemyId.Tektite);
                    const int slot = 0xd080;
                    native[slot] = 1; native[slot+1] = EnemyId.Tektite; native[slot+2] = 1;
                    native.Word(slot+0x0c, 20188); native.Word(slot+0x0a, 27258);
                    var seed = world.Random.CaptureState();
                    native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;
                    enemy.UpdateFrame(player.Position); native.AdvanceEnemies(world.FrameCounter);
                    FailIf(native[slot+0x10] != 0x32 || native[slot+4] != 8,
                        $"{game}: native Tektite must initialize SPEED_140 and state eight.");
                    enemy.Health = 1;
                    FailIf(!enemy.TakeDeferredSwordHit(source, 2), $"{game}: staged Tektite did not accept a lethal hit.");
                    enemy.ApplySwordKnockback(source, EnemyKnockbackStrength.Low);
                    int walls = EnemyAdjacentWallResolver.Shared.Probe(start, 18, p => room.IsSolid(p)).Bitset;
                    FailIf(enemy.KnockbackAngle != 18 || walls != 0x0c,
                        $"{game}: staged recoil must aim down-left with only its Y axis blocked: angle {enemy.KnockbackAngle}, walls ${walls:x2}.");
                    native[slot+0x29] = 0; native[slot+0x2a] = 0x80;
                    native[slot+0x2b] = (byte)enemy.InvincibilityCounter;
                    native[slot+0x2c] = 18; native[slot+0x2d] = (byte)enemy.KnockbackCounter;
                    for (int i = 0; i < 2; i++)
                    {
                        enemy.UpdateFrame(player.Position); native.AdvanceEnemies(world.FrameCounter+i+1);
                        FailIf(enemy.KnockbackCounter != native[slot+0x2d] ||
                            enemy.Position != new Vector2(native.Word(slot+0x0c), native.Word(slot+0x0a))/256,
                            $"{game}: wall recoil visit {i}: native counter {native[slot+0x2d]}, clone {enemy.KnockbackCounter}, native position {native.Word(slot+0x0c)}/{native.Word(slot+0x0a)}, clone {enemy.Position*256}.");
                    }
                    FailIf(enemy.KnockbackCounter != 0 || enemy.Position != new Vector2(19993,27258)/256,
                        $"{game}: partial movement below the native stored-speed threshold must stop recoil immediately.");
                }
                finally { enemy.Free(); }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedTektiteSwordLifecycle(bool water)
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
                // stage the enemy on the terrain used by its real native handler.
                var behavior = WaterTektiteBehaviorProfile.For(rooms.AssetRoot);
                byte dryFloor = game == OracleGame.Ages ? (byte)0x3a : (byte)0x04;
                for (int y = 2; y <= 6; y++)
                for (int x = 2; x <= 8; x++)
                    room.SetPositionTileAndCollision(new(x * 16 + 8, y * 16 + 8), water ? (byte)(x >= 5 ? behavior.FirstWaterTile : 0xa0) : dryFloor, 0, 0);
                player.WarpTo(new(72, 72));
                player.Face(Vector2I.Right);
                player.Inventory.GiveTreasure(TreasureId.Sword, 1);
                player.Inventory.EquipA(TreasureId.None);
                player.Inventory.EquipB(TreasureId.Sword);
                const int slot = 0xd080;
                int id = water ? EnemyId.WaterTektite : EnemyId.Tektite;
                string handler = water ? "waterTektite.s" : "tektite.s";
                var definition = EnemyDefinitionDatabase.For(rooms.AssetRoot).Get(id, 0);
                var source = new EnemyHandlerRegistry(rooms.AssetRoot).ResolveHandler(id, 0, handler).CombatSource(0, 0, handler);
                EnemyCharacter tektite;
                IRoomEntity adapter;
                if (water)
                {
                    var swimmer = new WaterTektiteCharacter();
                    swimmer.Initialize(definition, room, new(92, 72), world.Random);
                    tektite = swimmer;
                    adapter = new WaterTektiteRoomEntity(swimmer, source, session.Sound.PlaySound, () => null);
                }
                else
                {
                    var jumper = new TektiteCharacter();
                    jumper.Initialize(definition, room, new(92, 72), world.Random, session.Sound.PlaySound);
                    tektite = jumper;
                    adapter = new TektiteRoomEntity(jumper, source, session.Sound.PlaySound);
                }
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
                native[slot + 1] = (byte)id;
                native.Word(slot + 0x0c, 92 * 256);
                native.Word(slot + 0x0a, 72 * 256);
                FailIf(tektite.Health != native[slot + 0x29] || tektite.Health != 0 || !tektite.InitializationPending,
                    $"{game}: a newly allocated Tektite must have zero health until native state zero runs.");
                var app = new ApplicationValidationFixture(root);
                app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                native.AdvanceEnemies(world.FrameCounter);
                var initializedSeed = world.Random.CaptureState();
                FailIf(tektite.InitializationPending || tektite.Health != native[slot + 0x29] || tektite.Health == 0 ||
                    tektite.NativeStandardRandom != native[slot + 0x3d] ||
                    initializedSeed.Rng1 != native[0xff94] || initializedSeed.Rng2 != native[0xff95],
                    $"{game}: Tektite state zero must load native health and consume the shared scent RNG draw exactly once.");
                var physical = TasObjectSlots.Capture(session, player, true).Slots["enemy"][0];
                FailIf(physical.fields["var3e"] is not int reaction || reaction != native[slot + 0x3e],
                    $"{game}: Tektite native reaction byte differs on its first admitted update.");
                FailIf((tektite is WaterTektiteCharacter w ? w.State : (int)((TektiteCharacter)tektite).State) != 8 || native[slot + 4] != 8,
                    $"{game}: expected native state eight before the attack.");
                // one normal sword strike is lethal, so recoil and retirement
                // can be compared without introducing a second action.
                tektite.Health = native[slot + 0x29] = 1;
                int update = 0;
                bool hit = false, recoiled = false, retired = false;
                void Compare()
                {
                    native.UpdateCombatFrame(world.FrameCounter, ++update == 1 ? 2 : 0);
                    retired = native[slot] == 0;
                    FailIf((world.EnemySlots.At(0)?.Node != tektite) != retired,
                        $"{game} update {update}: sword death must retire on the native slot visit.");
                    if (retired) return;
                    if (water)
                    {
                        var fields = TasObjectSlots.Capture(session, player, true).Slots["enemy"][0].fields;
                        FailIf(fields["stun_counter"] is not int stun || stun != native[slot + 0x2e],
                            $"{game}: native Water Tektite stun byte differs at update {update}.");
                    }
                    var rng = world.Random.CaptureState();
                    FailIf(rng.Rng1 != native[0xff94] || rng.Rng2 != native[0xff95],
                        $"{game} update {update}: moving/recoiling Tektite RNG diverged.");
                    bool justHit = (native[slot + 0x2a] & 0x80) != 0;
                    int recoil = native[slot + 0x2d];
                    hit |= justHit;
                    recoiled |= hit && !justHit && recoil > 0;
                    FailIf(tektite.Health != native[slot + 0x29] || tektite.NativeHitPending != justHit ||
                        tektite.InvincibilityCounter != (sbyte)native[slot + 0x2b] || tektite.KnockbackCounter != recoil ||
                        tektite.Position != new Vector2(native.Word(slot + 0x0c), native.Word(slot + 0x0a)) / 256,
                        $"{game} update {update}: enemy movement, JUST_HIT or sword recoil diverged. HP {tektite.Health}/{native[slot+0x29]}, HIT {tektite.NativeHitPending}/{justHit}, invincibility {tektite.InvincibilityCounter}/{(sbyte)native[slot+0x2b]}, recoil {tektite.KnockbackCounter}/{recoil}, clone pos {tektite.Position} versus native {native.Word(slot+0x0c)/256f},{native.Word(slot+0x0a)/256f}, sword active {player.IsAttacking}/{native[0xd600]}, sword pos {native.Word(0xd60c)/256f},{native.Word(0xd60a)/256f}.");
                }
                app.StepLogicalUpdates(1, Vector2.Zero, ["item"], ["item"], batched, Compare);
                for (int i = 0; i < 80 && !retired; i++)
                    app.StepLogicalUpdates(1, Vector2.Zero, batched: batched, afterUpdate: Compare);
                FailIf(!hit || !recoiled || !retired,
                    $"{game}: a real sword hit must publish JUST_HIT, recoil, and delete (hit={hit}, recoil={recoiled}, deleted={retired}).");
            });
    }
}

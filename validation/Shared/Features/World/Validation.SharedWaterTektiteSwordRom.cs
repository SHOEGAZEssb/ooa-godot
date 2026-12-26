namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedWaterTektiteSwordRom() => ValidateSharedTektiteSwordLifecycle(water: true);

    private void ValidateSharedLandTektiteSwordRom() => ValidateSharedTektiteSwordLifecycle(water: false);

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

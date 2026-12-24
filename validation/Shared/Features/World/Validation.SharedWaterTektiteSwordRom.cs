namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedWaterTektiteSwordRom()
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
                // staging: Link stands on dry floor next to a native water-tile band.
                var behavior = WaterTektiteBehaviorProfile.For(rooms.AssetRoot);
                for (int y = 2; y <= 6; y++)
                for (int x = 2; x <= 8; x++)
                    room.SetPositionTileAndCollision(new(x * 16 + 8, y * 16 + 8), (byte)(x >= 5 ? behavior.FirstWaterTile : 0xa0), 0, 0);
                player.WarpTo(new(72, 72));
                player.Face(Vector2I.Right);
                player.Inventory.GiveTreasure(TreasureId.Sword, 1);
                player.Inventory.EquipA(TreasureId.None);
                player.Inventory.EquipB(TreasureId.Sword);
                const int slot = 0xd080, id = EnemyId.WaterTektite;
                var swimmer = new WaterTektiteCharacter();
                var definition = EnemyDefinitionDatabase.For(rooms.AssetRoot).Get(id, 0);
                swimmer.Initialize(definition, room, new(92, 72), world.Random);
                var source = new EnemyHandlerRegistry(rooms.AssetRoot).ResolveHandler(id, 0, "waterTektite.s").CombatSource(0, 0, "waterTektite.s");
                var adapter = new WaterTektiteRoomEntity(swimmer, source, session.Sound.PlaySound, () => null);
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
                FailIf(swimmer.Health != native[slot + 0x29] || swimmer.Health != 0 || !swimmer.InitializationPending,
                    $"{game}: a newly allocated Water Tektite must have zero health until native state zero runs.");
                var app = new ApplicationValidationFixture(root);
                app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                native.AdvanceEnemies(world.FrameCounter);
                var initializedSeed = world.Random.CaptureState();
                FailIf(swimmer.InitializationPending || swimmer.Health != native[slot + 0x29] || swimmer.Health == 0 ||
                    swimmer.NativeStandardRandom != native[slot + 0x3d] ||
                    initializedSeed.Rng1 != native[0xff94] || initializedSeed.Rng2 != native[0xff95],
                    $"{game}: Water Tektite state zero must load native health and consume the shared scent RNG draw exactly once.");
                FailIf(swimmer.State != 8 || native[slot + 4] != 8,
                    $"{game}: expected a swimming Water Tektite before the attack.");
                // one normal sword strike is lethal, so recoil and retirement
                // can be compared without introducing a second action.
                swimmer.Health = native[slot + 0x29] = 1;
                int update = 0;
                bool hit = false, recoiled = false, retired = false;
                void Compare()
                {
                    native.UpdateCombatFrame(world.FrameCounter, ++update == 1 ? 2 : 0);
                    retired = native[slot] == 0;
                    FailIf((world.EnemySlots.At(0)?.Node != swimmer) != retired,
                        $"{game} update {update}: sword death must retire on the native slot visit.");
                    if (retired) return;
                    var rng = world.Random.CaptureState();
                    FailIf(rng.Rng1 != native[0xff94] || rng.Rng2 != native[0xff95],
                        $"{game} update {update}: swimming/recoiling Water Tektite RNG diverged.");
                    bool justHit = (native[slot + 0x2a] & 0x80) != 0;
                    int recoil = native[slot + 0x2d];
                    hit |= justHit;
                    recoiled |= hit && !justHit && recoil > 0;
                    FailIf(swimmer.Health != native[slot + 0x29] || swimmer.NativeHitPending != justHit ||
                        swimmer.InvincibilityCounter != (sbyte)native[slot + 0x2b] || swimmer.KnockbackCounter != recoil ||
                        swimmer.Position != new Vector2(native.Word(slot + 0x0c), native.Word(slot + 0x0a)) / 256,
                        $"{game} update {update}: enemy movement, JUST_HIT or sword recoil diverged. HP {swimmer.Health}/{native[slot+0x29]}, HIT {swimmer.NativeHitPending}/{justHit}, invincibility {swimmer.InvincibilityCounter}/{(sbyte)native[slot+0x2b]}, recoil {swimmer.KnockbackCounter}/{recoil}, clone pos {swimmer.Position} versus native {native.Word(slot+0x0c)/256f},{native.Word(slot+0x0a)/256f}, sword active {player.IsAttacking}/{native[0xd600]}, sword pos {native.Word(0xd60c)/256f},{native.Word(0xd60a)/256f}.");
                }
                app.StepLogicalUpdates(1, Vector2.Zero, ["item"], ["item"], batched, Compare);
                for (int i = 0; i < 80 && !retired; i++)
                    app.StepLogicalUpdates(1, Vector2.Zero, batched: batched, afterUpdate: Compare);
                FailIf(!hit || !recoiled || !retired,
                    $"{game}: a real sword hit must publish JUST_HIT, recoil, and delete (hit={hit}, recoil={recoiled}, deleted={retired}).");
            });
    }
}

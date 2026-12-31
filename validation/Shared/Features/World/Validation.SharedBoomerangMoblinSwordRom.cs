namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedBoomerangMoblinSwordRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                if (game == OracleGame.Ages) root.LoadDebugRoom(4, 0x17);
                else root._seasonsGameplay!.DebugTravel(4, 0x14);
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
                const int slot = 0xd080, id = EnemyId.BoomerangMoblin;
                var moblin = new BoomerangMoblinCharacter();
                moblin.Initialize(EnemyDefinitionDatabase.For(rooms.AssetRoot).Get(id, 0), room, new(92, 72), world.Random);
                var source = new EnemyHandlerRegistry(rooms.AssetRoot).ResolveHandler(id, 0, "boomerangMoblin.s").CombatSource(0, 0, "boomerangMoblin.s");
                var adapter = new BoomerangMoblinRoomEntity(moblin, source, world, session.Sound.PlaySound);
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
                var app = new ApplicationValidationFixture(root);
                app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                native.AdvanceEnemies(world.FrameCounter);
                // one normal sword strike is lethal, so recoil and retirement
                // can be compared without introducing a second action.
                moblin.Health = native[slot + 0x29] = 1;
                int update = 0;
                bool hit = false, recoiled = false, retired = false;
                void Compare()
                {
                    native.UpdateCombatFrame(world.FrameCounter, ++update == 1 ? 2 : 0);
                    retired = native[slot] == 0;
                    FailIf((world.EnemySlots.At(0)?.Node != moblin) != retired,
                        $"{game} update {update}: sword death must retire on the native slot visit.");
                    if (retired) return;
                    var actual = TasObjectSlots.Capture(session, player, true).Slots["enemy"][0];
                    foreach (var (field, offset) in new (string, int)[]
                    {
                        ("state",4), ("counter1",6), ("angle",9), ("speed",0x10)
                    })
                        FailIf(!actual.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[slot + offset],
                            $"{game} update {update}: actual Moblin {field} differs.");

                    bool justHit = (native[slot + 0x2a] & 0x80) != 0;
                    int recoil = native[slot + 0x2d];
                    hit |= justHit;
                    recoiled |= hit && !justHit && recoil > 0;
                    FailIf(moblin.Health != native[slot + 0x29] || moblin.NativeHitPending != justHit ||
                        moblin.InvincibilityCounter != (sbyte)native[slot + 0x2b] || moblin.KnockbackCounter != recoil ||
                        moblin.Position != new Vector2(native.Word(slot + 0x0c), native.Word(slot + 0x0a)) / 256,
                        $"{game} update {update}: enemy movement, JUST_HIT or sword recoil diverged. HP {moblin.Health}/{native[slot+0x29]}, HIT {moblin.NativeHitPending}/{justHit}, invincibility {moblin.InvincibilityCounter}/{(sbyte)native[slot+0x2b]}, recoil {moblin.KnockbackCounter}/{recoil}, clone pos {moblin.Position} versus native {native.Word(slot+0x0c)/256f},{native.Word(slot+0x0a)/256f}, sword active {player.IsAttacking}/{native[0xd600]}, sword pos {native.Word(0xd60c)/256f},{native.Word(0xd60a)/256f}.");
                }
                app.StepLogicalUpdates(1, Vector2.Zero, ["item"], ["item"], batched, Compare);
                for (int i = 0; i < 80 && !retired; i++)
                    app.StepLogicalUpdates(1, Vector2.Zero, batched: batched, afterUpdate: Compare);
                FailIf(!hit || !recoiled || !retired,
                    $"{game}: a real sword hit must publish JUST_HIT, recoil, and delete (hit={hit}, recoil={recoiled}, deleted={retired}).");
            });
    }
}

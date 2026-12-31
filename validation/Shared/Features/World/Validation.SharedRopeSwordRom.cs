namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedEnemyAnimationDirectionRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                if (game == OracleGame.Ages) root.LoadDebugRoom(4, 0x70);
                else root._seasonsGameplay!.DebugTravel(4, 0x34);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var room = rooms.CurrentRoom;
                var player = root._scene.Player;
                world.Clear();
                for (int y = 2; y <= 6; y++)
                for (int x = 2; x <= 8; x++)
                    room.SetPositionTileAndCollision(new(x * 16 + 8, y * 16 + 8), 0xa0, 0, 0);
                player.WarpTo(new(40, 40));

                const int slot = 0xd080;
                var point = new Vector2(80, 72);
                foreach (int id in new[] { EnemyId.Rope, EnemyId.Octorok })
                {
                    world.Clear();
                    var native = SharedNativeEnemyReference(rooms, player, id);
                    native[slot] = 1; native[slot+1] = (byte)id;
                    native.Word(slot+10, (int)point.Y*256);
                    native.Word(slot+12, (int)point.X*256);
                    var initial = world.Random.CaptureState();
                    native[0xff94] = initial.Rng1; native[0xff95] = initial.Rng2;
                    FailIf(!world.TrySpawnEnemy(id, 0, point, "native animation direction fixture", out var error), error);
                    var actor = world.Entities<EnemyCharacter>().Single();
                    if (actor is RopeCharacter rope) rope.PrepareForScreenTransition();
                    else ((OctorokCharacter)actor).UpdateFrame(player.Position);
                    native.AdvanceEnemies(0);
                    FailIf(actor.Animation.RemainingUpdates != native[slot+0x20] ||
                        actor.AnimationParameter != native[slot+0x21], $"{game}: state-zero animation differs.");
                    int angle;
                    Func<OracleRandomResult, bool> choose;
                    if (actor is RopeCharacter r)
                    {
                        // State8 falls directly into the wander handler; with a
                        // terminal counter it selects a new horizontal angle.
                        FailIf(native[slot+8] != 0xff || native[slot+4] != 8,
                            $"{game}: native Rope must retain its unset direction after state zero.");
                        native[slot+6] = 1; r.Counter = 1;
                        angle = ObjectAngle.Left;
                        choose = draw => (draw.High & 0x18) == angle;
                    }
                    else
                    {
                        var octorok = (OctorokCharacter)actor;
                        angle = octorok.Angle;
                        native[slot+4] = 9; native[slot+6] = 1;
                        octorok.SetStateForValidation(OctorokState.Standing, counter1: 1, angle: angle);
                        choose = draw => (draw.Low & 0x18) == angle && (draw.High & 3) != 0;
                    }
                    // Select a real existing RNG state with the intended
                    // native direction, then execute both live handlers.
                    var probe = new OracleRandom();
                    probe.RestoreState(world.Random.CaptureState());
                    OracleRandomState seed;
                    do { seed = probe.CaptureState(); } while (!choose(probe.Next()));
                    world.Random.RestoreState(seed);
                    native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;
                    actor.Animation.SetFrameCounter(5); native[slot+0x20] = 5;
                    if (actor is RopeCharacter moving) moving.UpdateFrame(player.Position);
                    else ((OctorokCharacter)actor).UpdateFrame(player.Position);
                    native.AdvanceEnemies(1);
                    var observed = world.Random.CaptureState();
                    FailIf(native[slot+9] != angle || native[slot+0x20] != (id == EnemyId.Rope ? 16 : 5) ||
                        actor.Animation.RemainingUpdates != native[slot+0x20] ||
                        actor.AnimationParameter != native[slot+0x21] ||
                        observed.Rng1 != native[0xff94] || observed.Rng2 != native[0xff95],
                        $"{game} enemy ${id:x2}: direction update must restart only on the native direction change; " +
                        $"angle={native[slot+9]:x2}, counter={actor.Animation.RemainingUpdates}/{native[slot+0x20]}.");
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedRopeSwordRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (bool hook in game == OracleGame.Ages ? new[] { false, true } : new[] { false })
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
                player.Inventory.GiveTreasure(hook ? TreasureId.SwitchHook : TreasureId.Sword, 1);
                player.Inventory.EquipA(hook ? TreasureId.SwitchHook : TreasureId.None);
                player.Inventory.EquipB(hook ? TreasureId.None : TreasureId.Sword);
                const int slot = 0xd080, id = EnemyId.Rope;
                var rope = new RopeCharacter();
                rope.Initialize(EnemyDefinitionDatabase.For(rooms.AssetRoot).Get(id, 0), room, new(92, 72), world.Random, session.Sound.PlaySound);
                var source = new EnemyHandlerRegistry(rooms.AssetRoot).ResolveHandler(id, 0, "rope.s").CombatSource(0, 0, "rope.s");
                var adapter = new RopeRoomEntity(rope, source, session.Sound.PlaySound, world);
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
                FailIf(rope.Health != native[slot + 0x29] || rope.Health != 0 || !rope.InitializationPending,
                    $"{game}: a newly allocated Rope must have zero health until native state zero runs.");
                var app = new ApplicationValidationFixture(root);
                app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                native.AdvanceEnemies(world.FrameCounter);
                var initializedSeed = world.Random.CaptureState();
                FailIf(rope.InitializationPending || rope.Health != native[slot + 0x29] || rope.Health == 0 ||
                    rope.NativeStandardRandom != native[slot + 0x3d] ||
                    initializedSeed.Rng1 != native[0xff94] || initializedSeed.Rng2 != native[0xff95],
                    $"{game}: Rope state zero must load native health and consume the shared scent RNG draw exactly once.");
                // one normal sword or Hook strike is lethal, so recoil and retirement
                // can be compared without introducing a second action.
                rope.Health = native[slot + 0x29] = 1;
                int update = 0;
                bool hit = false, recoiled = false, retired = false;
                void Compare()
                {
                    native.UpdateCombatFrame(world.FrameCounter, ++update == 1 ? hook ? 1 : 2 : 0);
                    retired = native[slot] == 0;
                    FailIf((world.EnemySlots.At(0)?.Node != rope) != retired,
                        $"{game} update {update}: sword death must retire on the native slot visit.");
                    if (retired) return;
                    FailIf(rope.Animation.RemainingUpdates != native[slot + 0x20] ||
                        rope.AnimationParameter != native[slot + 0x21],
                        $"{game} Rope update {update}: animation {rope.AnimationIndex}:{rope.Animation.RemainingUpdates}/{native[slot+0x20]}, parameter {rope.AnimationParameter}/{native[slot+0x21]}.");
                    bool justHit = (native[slot + 0x2a] & 0x80) != 0;
                    int recoil = native[slot + 0x2d];
                    hit |= justHit;
                    recoiled |= hit && !justHit && recoil > 0;
                    FailIf(rope.Health != native[slot + 0x29] || rope.NativeHitPending != justHit ||
                        rope.InvincibilityCounter != (sbyte)native[slot + 0x2b] || rope.KnockbackCounter != recoil ||
                        rope.Position != new Vector2(native.Word(slot + 0x0c), native.Word(slot + 0x0a)) / 256,
                        $"{game} update {update}: enemy movement, JUST_HIT or sword recoil diverged. HP {rope.Health}/{native[slot+0x29]}, HIT {rope.NativeHitPending}/{justHit}, invincibility {rope.InvincibilityCounter}/{(sbyte)native[slot+0x2b]}, recoil {rope.KnockbackCounter}/{recoil}, clone pos {rope.Position} versus native {native.Word(slot+0x0c)/256f},{native.Word(slot+0x0a)/256f}, sword active {player.IsAttacking}/{native[0xd600]}, sword pos {native.Word(0xd60c)/256f},{native.Word(0xd60a)/256f}.");
                }
                string action = hook ? "attack" : "item";
                app.StepLogicalUpdates(1, Vector2.Zero, [action], [action], batched, Compare);
                for (int i = 0; i < 80 && !retired; i++)
                    app.StepLogicalUpdates(1, Vector2.Zero, batched: batched, afterUpdate: Compare);
                FailIf(!hit || !recoiled || !retired,
                    $"{game}: a real sword/Hook hit must publish JUST_HIT, recoil, and delete (hit={hit}, recoil={recoiled}, deleted={retired}).");
            });
    }
}

namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedSwitchHookStateRom()
    {
        // Ages has a real Hook ITEM; Seasons retains the shared ENEMY state-$03
        // handler but has no selectable Hook. This stages its source registers,
        // not new gameplay content. Existing Ages fixtures exercise real contact.
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (int releaseHeight in new[] { 0, -4 })
            WithGameplayCheckpoint(game, root =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                if (game == OracleGame.Ages) root.LoadDebugRoom(4, 0x70);
                else root._seasonsGameplay!.DebugTravel(4, 0x34);
                var room = rooms.CurrentRoom;
                byte floor = game == OracleGame.Ages ? (byte)0x3a : (byte)0x04;
                foreach (var point in new Vector2[] { new(88, 72), new(104, 88) })
                    room.SetPositionTileAndCollision(point, floor, 0, 0);
                var random = new OracleRandom();
                var seed = random.CaptureState() with { Rng1 = 0x39, Rng2 = 0x87 };
                random.RestoreState(seed);
                var enemy = new TektiteCharacter();
                try
                {
                    var start = new Vector2(88.25f, 72.5f);
                    enemy.Initialize(EnemyDefinitionDatabase.For(rooms.AssetRoot).Get(EnemyId.Tektite),
                        room, start, random, _ => { });
                    var native = SharedNativeEnemyReference(rooms, player, EnemyId.Tektite);
                    const int at = 0xd080;
                    native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;
                    native[0xcd00] = 1; native[at] = 1; native[at + 1] = EnemyId.Tektite;
                    native.Word(at + 10, (int)(start.Y * 256));
                    native.Word(at + 12, (int)(start.X * 256));
                    int update = 0;
                    void Tick()
                    {
                        enemy.UpdateFrame(new(100, 72), ++update);
                        native.AdvanceEnemies(update);
                        var actual = random.CaptureState();
                        FailIf((int)enemy.State != native[at + 4] || enemy.SwitchHookSubstate != native[at + 5] ||
                            enemy.Counter1 != native[at + 6] || enemy.Counter2 != native[at + 7] ||
                            enemy.Position != new Vector2(native.Word(at + 12), native.Word(at + 10)) / 256 ||
                            enemy.ZFixed != unchecked((short)native.Word(at + 14)) ||
                            enemy.CollisionEnabled != ((native[at + 0x24] & 0x80) != 0) ||
                            enemy.NativeVisibleFlags != native[at + 0x1a] ||
                            actual.Rng1 != native[0xff94] || actual.Rng2 != native[0xff95] ||
                            actual.Calls - seed.Calls != native.RandomCalls,
                            $"{game}: common Tektite Hook state/position/collision/RNG differs at update {update}.");
                    }
                    Tick(); // independent source state zero, then a declared Hook contact.
                    enemy.BeginSwitchHook(new(87, 72));
                    native[at + 4] = 3; native[at + 5] = 0;
                    native[at + 0x24] &= 0x7f; native[at + 0x2d] = 0; native[at + 0x2e] = 0;
                    native[at + 0x2c] = ObjectAngle.Right;
                    FailIf(!enemy.SwitchHookHeld || enemy.KnockbackAngle != native[at + 0x2c] ||
                        enemy.KnockbackCounter != native[at + 0x2d], $"{game}: shared Hook entry differs.");
                    Tick(); Tick();
                    enemy.CopySwitchHookPosition(new(104, 88), releaseHeight);
                    native[at + 11] = 88; native[at + 13] = 104;
                    native[at + 15] = unchecked((byte)releaseHeight);
                    enemy.SwapSwitchHook(); native[at + 5] = 2;
                    Tick();
                    enemy.ReleaseSwitchHook(); native[at + 5] = 3;
                    FailIf(enemy.SwitchHookHeld, $"{game}: released enemy remains held.");
                    int ticks = 0;
                    do { Tick(); ticks++; } while (enemy.State == TektiteState.SwitchHook && ticks < 20);
                    FailIf(enemy.State != TektiteState.Waiting || ticks != (releaseHeight == 0 ? 1 : 9),
                        $"{game}: common Hook fall did not return to native state eight on the source visit.");
                }
                finally { enemy.Free(); }
            });
    }
}

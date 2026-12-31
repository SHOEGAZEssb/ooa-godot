namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedCheepCheepRom()
    {
        foreach (var game in new[] { OracleGame.Seasons, OracleGame.Ages })
            WithGameplayCheckpoint(game, (root, batched) => CheckCheepCheepRooms(root, game, batched));
    }

    private static void CheckCheepCheepRooms(FrontendValidationRoot root, OracleGame game, bool batched)
    {
        bool ages = game == OracleGame.Ages;
        var session = root._gameplaySession!;
        var entities = session.Entities;
        var link = root._scene.Player;
        var app = new ApplicationValidationFixture(root);
        // decompress objectGfxHeaderTable[$a4/$8d] at tile zero for the four swimming poses.
        var graphics = new LinkCollisionRom(game: game);
        graphics.Call(ages ? 0x050b : 0x04e7, bank: 0, accumulator: 0x0f);
        graphics.Call(ages ? 0x0672 : 0x064e, speed: 31, angle: ages ? 0xec : 0xea,
            bank: 0, objectPage: 0x80, objectOffset: 0, dataAddress: ages ? 0x43ab : 0x6c5c, restoresBank: false);
        var poses = new HashSet<(int Animation, int Frame)>();
        // group $7 uses the group5MapXXObjectData roots in banks $12/$11.
        (int Room, int Address, int Count)[] cases = ages ? [(0x47, 0x70bf, 2)] :
            [(0xe1, 0x6dd8, 2), (0xe0, 0x6dd4, 3), (0xe6, 0x6ddc, 3), (0xe7, 0x6de0, 3),
             (0xe9, 0x6e04, 6), (0xea, 0x6e08, 5)];
        foreach (var (room, address, count) in cases)
        {
            string context = $"{game} $7:${room:x2} ENEMY $2c batch={batched}";
            if (ages) root.LoadDebugRoom(7, room);
            else root._seasonsGameplay!.LoadRoom(room, 0, group: 7);
            link.WarpTo(new(32, 72));
            link.BeginCutsceneControl();
            var seed = entities.Random.CaptureState();
            var rom = SharedNativeEnemyReference(session.Rooms, link, 0x2c);
            rom[0xff94] = seed.Rng1;
            rom[0xff95] = seed.Rng2;
            if (ages) rom[0xcc05] = 2; // checkSkipPointer requires bit 1 at the Ages parser entry.
            rom.ParseObjectAddress(address);
            rom[0xcd00] = 1;
            int tick = 0, startFrame = entities.FrameCounter;
            FailIf(entities.Entities<CheepCheepCharacter>().Count != count,
                $"{context} expected {count} parameterized fish.");
            void Compare()
            {
                var rng = entities.Random.CaptureState();
                FailIf(entities.RoomEnemyCount != 0 || rom[0xcdd1] != 0 ||
                    rng.Calls - seed.Calls != rom.RandomCalls || rng.Rng1 != rom[0xff94] || rng.Rng2 != rom[0xff95],
                    $"{context} update {tick}: uncounted placement or RNG draws {rng.Calls - seed.Calls}/{rom.RandomCalls}.");
                for (int slot = 0; slot < count; slot++)
                {
                    int at = 0xd080 + 0x100 * slot;
                    string where = $"{context} slot {slot} update {tick}";
                    if (entities.EnemySlots.Resolve(slot) is not CheepCheepRoomEntity { Node: CheepCheepCharacter fish } adapter)
                        throw new InvalidOperationException($"{where}: missing Cheep Cheep.");
                    var physical = TasObjectSlots.Capture(session, link, true).Slots["enemy"][slot];
                    FailIf(!physical.fields.TryGetValue("enabled", out var enabled) || Convert.ToInt32(enabled) != rom[at],
                        $"{where}: the actual parameter-enemy allocation byte differs.");
                    var xy = new Vector2(rom.Word(at + 12), rom.Word(at + 10)) / 256;
                    FailIf(rom[at] == 0 || rom[at + 1] != 0x2c ||
                        fish.Record.AssetRoot != session.Rooms.AssetRoot || fish.Record.SubId != rom[at + 2] ||
                        fish.NativeTravelCounter != rom[at + 3] || fish.NativeSpeed != rom[at + 0x10] ||
                        fish.State != rom[at + 4] || fish.Counter != rom[at + 6] || fish.Angle != rom[at + 9] ||
                        fish.Health != rom[at + 0x29] ||
                        SomariaPrivate<Vector2>(fish, "_precisePosition") != xy || fish.Position != xy.Floor() ||
                        fish.Visible != ((rom[at + 0x1a] & 0x80) != 0),
                        $"{where}: state {fish.State}/{rom[at + 4]}, counter {fish.Counter}/{rom[at + 6]}, XY {fish.Position}/{xy}.");
                    if (tick == 0) continue;
                    FailIf(adapter.DimitriCollisionMode != (rom[at + 0x25] & 0x7f) ||
                        fish.AnimationIndex != rom[at + 8] || fish.Animation.RemainingUpdates != rom[at + 0x20] ||
                        fish.AnimationParameter != rom[at + 0x21],
                        $"{where}: collision mode, HP or animation timing differs.");
                    if (poses.Add((fish.AnimationIndex, fish.AnimationFrame)))
                        CompareObjectPixels(game, rom, graphics, fish.CurrentDrawTexture, fish.Animation.CurrentOffset,
                            at, where, tileBase: 6);
                }
            }
            Compare();
            // $e1's first distance $80 doubles to $00. Include both 256-update legs and the next move.
            int updates = room == 0xe1 ? 2 + 2 * (256 + 60) + 1 : room is 0x47 or 0xe0 ? 2 + 128 + 60 + 1 : 3;
            app.Step(updates, Vector2.Zero, batched: batched, afterUpdate: () =>
            {
                rom.AdvanceEnemies(startFrame + ++tick);
                Compare();
            });
            link.EndCutsceneControl();
            if (room == (ages ? 0x47 : 0xe1))
            {
                // Stage a body overlap after the patrol proof; compare the real
                // native collision scan and next enemy handler, not a forced hit flag.
                const int slot = 0xd080;
                var adapter = (CheepCheepRoomEntity)entities.EnemySlots.Resolve(0)!;
                var fish = (CheepCheepCharacter)adapter.Node;
                link.WarpTo(fish.Position);
                rom.Word(0xd00c, (int)link.Position.X * 256);
                rom.Word(0xd00a, (int)link.Position.Y * 256);
                rom[0xcbca] = 0;
                rom[0xd01a] = 0xc1;
                rom[0xd024] = 0x80;
                rom.CheckEnemyAndPartCollisions();
                adapter.HandleLinkContact(link);
                bool pending = (rom[slot + 0x2a] & 0x80) != 0;
                FailIf(!pending || !fish.NativeHitPending || fish.Health != rom[slot + 0x29],
                    $"{context}: contact must publish native JUST_HIT without hurting the fish.");
                fish.UpdateFrame();
                rom.AdvanceEnemies(startFrame + ++tick);
                var next = new Vector2(rom.Word(slot + 12), rom.Word(slot + 10)) / 256;
                FailIf(fish.NativeHitPending || (rom[slot + 0x2a] & 0x80) != 0 ||
                    fish.State != rom[slot + 4] || fish.Counter != rom[slot + 6] ||
                    SomariaPrivate<Vector2>(fish, "_precisePosition") != next,
                    $"{context}: JUST_HIT must clear and continue the patrol on the next visit.");
            }
        }
        FailIf(poses.Count != 4, $"{game} ENEMY $2c must display both frames in both directions.");
    }
}

namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedCrowRom()
    {
        foreach (var game in new[] { OracleGame.Seasons, OracleGame.Ages })
            WithGameplayCheckpoint(game, (root, batched) => CheckCrowRooms(root, game, batched));
    }

    private static void CheckCrowRooms(FrontendValidationRoot root, OracleGame game, bool batched)
    {
        const int first = 0xd080, stride = 0x100, active = 0x80, warp = 0xf0;
        const int rng1 = 0xff94, rng2 = 0xff95, count = 0xcdd1, control = 0xcbca;
        bool ages = game == OracleGame.Ages;
        int room = ages ? 0x0c : 0x1e;
        var session = root._gameplaySession!;
        var entities = session.Entities;
        var link = root._scene.Player;
        var app = new ApplicationValidationFixture(root);
        // decompress the native Crow sheet (objectGfxHeaderTable $93/$78) at tile zero.
        var graphics = new LinkCollisionRom(game: game);
        graphics.Call(ages ? 0x050b : 0x04e7, bank: 0, accumulator: 0x0f);
        graphics.Call(ages ? 0x0672 : 0x064e, speed: 31, angle: ages ? 0xeb : 0xea,
            bank: 0, objectPage: 0x80, objectOffset: 0, dataAddress: ages ? 0x6a1a : 0x4e7a, restoresBank: false);

        foreach (int season in ages ? new[] { 0 } : new[] { 0, 2, 3 })
        {
            // Seasons condition $04 adds a second $24 placement in autumn. Ages uses one $44.
            int expected = ages || season == 2 ? 2 : 1;
            string context = $"{game} $0:${room:x2} ENEMY $41:$01 season {season} batch={batched}";
            entities.ClearRecentEnemyDefeats();
            if (ages) root.LoadDebugRoom(0, room);
            else root._seasonsGameplay!.LoadRoom(room, season, spawn: false);
            link.WarpTo(new(batched ? 104 : 56, 72));
            link.Face(Vector2I.Right);
            var seed = entities.Random.CaptureState() with { Rng1 = 0x37, Rng2 = 0x0d };
            entities.Random.RestoreState(seed);
            entities.LoadRoom(0, session.Rooms.CurrentRoom, EnemyPlacementContext.FromWarpDestination(warp));
            var rom = SharedNativeEnemyReference(session.Rooms, link, 0x41);
            rom[rng1] = seed.Rng1;
            rom[rng2] = seed.Rng2;
            if (ages) rom[0xcc05] = 2;
            rom[0xcc32] = (byte)season;
            rom[0xcc4a] = warp;
            rom[0xcd00] = 0;
            rom.GeneratePlacementBuffer();
            rom.ParseObjectAddress(ages ? 0x5a0f : 0x696c);
            rom[0xcd00] = 1;
            rom[control] = 0;
            rom[0xd008] = 1;
            rom[0xd009] = 8;
            rom.InitializeWalkingAnimation();
            int tick = 0, startFrame = entities.FrameCounter;
            var poses = new HashSet<(int Animation, int Frame)>();
            var crows = entities.Entities<CrowCharacter>();
            FailIf(crows.Count != expected || entities.EnemySlots.ReservedCount != expected || rom[count] != expected,
                $"{context} expected {expected} Crows, got {crows.Count}/{rom[count]}.");

            void Compare()
            {
                var rng = entities.Random.CaptureState();
                FailIf(entities.RoomEnemyCount != rom[count] || rng.Calls - seed.Calls != rom.RandomCalls ||
                    rng.Rng1 != rom[rng1] || rng.Rng2 != rom[rng2],
                    $"{context} update {tick} count {entities.RoomEnemyCount}/{rom[count]}, RNG {rng.Calls - seed.Calls}/{rom.RandomCalls}.");
                for (int slot = 0; slot < expected; slot++)
                {
                    int at = first + stride * slot;
                    string where = $"{context} slot {slot} update {tick}";
                    if (entities.EnemySlots.Resolve(slot) is not CrowRoomEntity { Node: CrowCharacter crow } adapter)
                        throw new InvalidOperationException($"{where} missing Crow.");
                    var xy = new Vector2(rom.Word(at + 12), rom.Word(at + 10)) / 256;
                    FailIf(rom[at] == 0 || rom[at + 1] != 0x41 || rom[at + 2] != 1 ||
                        crow.Record.AssetRoot != session.Rooms.AssetRoot || crow.Record.SubId != 1 ||
                        crow.SourceState != rom[at + 4] || crow.Counter1 != rom[at + 6] || crow.Counter2 != rom[at + 7] ||
                        crow.Angle != rom[at + 9] || crow.PrecisePosition != xy || crow.Z != unchecked((sbyte)rom[at + 15]) ||
                        crow.Visible != ((rom[at + 0x1a] & active) != 0) || crow.CollisionEnabled != ((rom[at + 0x24] & active) != 0),
                        $"{where} state {crow.SourceState}/{rom[at + 4]}, wait {crow.Counter1}/{rom[at + 6]}, XY {crow.PrecisePosition}/{xy}.");
                    if (tick == 0) continue;
                    FailIf(adapter.DimitriCollisionMode != rom[at + 0x25] || crow.Health != rom[at + 0x29] ||
                        crow.AnimationIndex != rom[at + 0x31] || crow.Animation.RemainingUpdates != rom[at + 0x20],
                        $"{where} collision mode, HP or animation timing differs.");
                    if (crow.Visible && poses.Add((crow.AnimationIndex, crow.AnimationFrame)))
                        CompareObjectPixels(game, rom, graphics, crow.CurrentDrawTexture, crow.Animation.CurrentOffset,
                            at, where, tileBase: 0);
                }
            }

            Compare();
            foreach (var movement in new[] { Vector2.Right, Vector2.Zero })
                app.Step(1, movement, batched: batched, afterUpdate: () =>
                {
                    rom.UpdateCombatFrame(startFrame + ++tick, movement == Vector2.Right ? 0x10 : 0);
                    FailIf(link.PrecisePosition != new Vector2(rom.Word(0xd00c), rom.Word(0xd00a)) / 256,
                        $"{context} update {tick} Link movement differs.");
                    Compare();
                });
            FailIf(crows[0].Counter1 != 60 || expected == 2 && crows[1].Counter1 != 240,
                $"{context} expected the first and second physical slots to wait 60 and 240 updates.");

            // hold the target and isolate flight from contact through exit and the next attack.
            link.BeginCutsceneControl();
            entities.DisableLinkCollisionsAndMenu();
            rom[control] = 1;
            int launches = 0;
            app.Step(650, Vector2.Zero, batched: batched, afterUpdate: () =>
            {
                bool waiting = rom[first + 4] == 9;
                rom.AdvanceEnemies(startFrame + ++tick);
                Compare();
                if (waiting && rom[first + 4] == 10) launches++;
            });
            FailIf(launches < 2 || poses.Count < 2, $"{context} expected repeated flight and both wing frames.");
            entities.EnableLinkCollisionsAndMenu();
            link.EndCutsceneControl();
        }
        if (!ages) CheckSeasonsPerchedCrowFixture(root, graphics, batched);
    }

    // Seasons has the shared $41:$00 handler but no perched placement.
    private static void CheckSeasonsPerchedCrowFixture(FrontendValidationRoot root, LinkCollisionRom graphics, bool batched)
    {
        const int at = 0xd080;
        const byte x = 72, y = 40;
        const string context = "Seasons ENEMY $41:$00 fixed placement fixture";
        var session = root._gameplaySession!;
        var entities = session.Entities;
        var link = root._scene.Player;
        entities.Clear();
        link.WarpTo(new(88, 72));
        link.BeginCutsceneControl();
        entities.DisableLinkCollisionsAndMenu();
        var seed = entities.Random.CaptureState();
        var rom = SharedNativeEnemyReference(session.Rooms, link, 0x41);
        rom[0xff94] = seed.Rng1;
        rom[0xff95] = seed.Rng2;
        rom.ParseObjectStream([0xf7, 0, 0x41, 0, y, x, 0xff]);
        rom[0xcd00] = 1;
        var room = session.Rooms.CurrentRoom;
        var row = new RoomObjectRecord(0, room.Id, 0, RoomObjectKind.FixedEnemy, 0x41, 0, 0, 1, y, x,
            room.GetPackedPosition(new(x, y)), 0xff) { SourceOverride = context };
        EnemyPlacementReservations.BeginRoomParse(session.Rooms.RuntimeState);
        foreach (var actor in entities.PlaceRoomObject(row, room, EnemyPlacementContext.Unrestricted))
            entities.AddEntity(actor);
        var crow = entities.Entities<CrowCharacter>().Single();
        int tick = 0, startFrame = entities.FrameCounter;
        // initialization, approach, 25 rising updates, then the first charge movement.
        new ApplicationValidationFixture(root).Step(28, Vector2.Zero, batched: batched, afterUpdate: () =>
        {
            rom.AdvanceEnemies(startFrame + ++tick);
            var rng = entities.Random.CaptureState();
            FailIf(crow.SourceState != rom[at + 4] || crow.Counter1 != rom[at + 6] || crow.Counter2 != rom[at + 7] ||
                crow.Angle != rom[at + 9] || crow.Z != unchecked((sbyte)rom[at + 15]) ||
                crow.PrecisePosition != new Vector2(rom.Word(at + 12), rom.Word(at + 10)) / 256 ||
                crow.CollisionEnabled != ((rom[at + 0x24] & 0x80) != 0) || !crow.Visible ||
                rng.Calls - seed.Calls != rom.RandomCalls || rng.Rng1 != rom[0xff94] || rng.Rng2 != rom[0xff95],
                $"{context} update {tick} state {crow.SourceState}/{rom[at + 4]} or charge differs.");
            CompareObjectPixels(OracleGame.Seasons, rom, graphics, crow.CurrentDrawTexture, crow.Animation.CurrentOffset,
                at, context, tileBase: 0);
        });
        FailIf(crow.State != CrowState.Charging, $"{context} did not launch.");
        entities.EnableLinkCollisionsAndMenu();
        link.EndCutsceneControl();
    }
}

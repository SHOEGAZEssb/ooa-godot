namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedSandCrabRom()
    {
        foreach (var game in new[] { OracleGame.Seasons, OracleGame.Ages })
            WithGameplayCheckpoint(game, (root, batched) => CheckSandCrabs(root, game, batched));
    }

    private static void CheckSandCrabs(FrontendValidationRoot root, OracleGame game, bool batched)
    {
        const int warp = 0xf0, count = 2;
        bool ages = game == OracleGame.Ages;
        var session = root._gameplaySession!;
        var entities = session.Entities;
        var link = root._scene.Player;
        var app = new ApplicationValidationFixture(root);
        var graphics = new LinkCollisionRom(game: game);
        graphics.Call(ages ? 0x050b : 0x04e7, bank: 0, accumulator: 0x0f);
        graphics.Call(ages ? 0x0672 : 0x064e, speed: 31, angle: ages ? 0x6b : 0x6a,
            bank: 0, objectPage: 0x80, objectOffset: 0, dataAddress: ages ? 0x6bf6 : 0x5056, restoresBank: false);
        var poses = new HashSet<int>();
        (int Room, int Root)[] cases = ages ? [(0xb9, 0x5db5)] : [(0xe4, 0x67a5), (0xe5, 0x67ae)];
        foreach (var (room, address) in cases)
        {
            string context = $"{game} $0:${room:x2} ENEMY $1a:$00 batch={batched}";
            entities.ClearRecentEnemyDefeats();
            if (ages) root.LoadDebugRoom(0, room);
            else root._seasonsGameplay!.LoadRoom(room, 0, spawn: false);
            link.WarpTo(new(72, 40));
            // Native DISABLE_LINK freezes state01 without inventing a
            // cutscene-control state that the beach PARTs cannot sample.
            byte previousMask = session.Rooms.RuntimeState.ReadField("wDisabledObjects");
            var seed = entities.Random.CaptureState() with { Rng1 = 0x37, Rng2 = 0x0d };
            entities.Random.RestoreState(seed);
            entities.LoadRoom(0, session.Rooms.CurrentRoom, EnemyPlacementContext.FromWarpDestination(warp));
            session.Rooms.RuntimeState.SetField("wDisabledObjects", 1);
            var rom = SharedNativeEnemyReference(session.Rooms, link, 0x1a);
            rom.SetNativeByte(session.Rooms.RuntimeState.FieldAddress("wDisabledObjects"), 1);
            rom[0xff94] = seed.Rng1;
            rom[0xff95] = seed.Rng2;
            if (ages) rom[0xcc05] = 2;
            rom[0xcc4a] = warp;
            rom[0xcd00] = 0;
            rom.GeneratePlacementBuffer();
            rom.ParseObjectAddress(address);
            rom[0xcd00] = 1;
            int tick = 0, start = entities.FrameCounter;
            void Compare()
            {
                var rng = entities.Random.CaptureState();
                FailIf(entities.EnemySlots.ReservedCount != count || entities.RoomEnemyCount != count ||
                    rom[0xcdd1] != count || rng.Calls - seed.Calls != rom.RandomCalls ||
                    rng.Rng1 != rom[0xff94] || rng.Rng2 != rom[0xff95],
                    $"{context} update {tick} count {entities.RoomEnemyCount}/{rom[0xcdd1]}, RNG {rng.Calls - seed.Calls}/{rom.RandomCalls}.");
                for (int slot = 0; slot < count; slot++)
                {
                    int at = 0xd080 + slot * 0x100;
                    string where = $"{context} slot {slot} update {tick}";
                    if (entities.EnemySlots.At(slot)?.PresentationNode is not SandCrabCharacter crab)
                        throw new InvalidOperationException($"{where} missing Sand Crab.");
                    var xy = new Vector2(rom.Word(at + 12), rom.Word(at + 10)) / 256;
                    FailIf(rom[at + 1] != 0x1a || crab.Record.AssetRoot != session.Rooms.AssetRoot ||
                        (int)crab.State != rom[at + 4] || crab.Counter != rom[at + 6] ||
                        crab.Position != xy || crab.Health != rom[at + 0x29] || crab.Visible != ((rom[at + 0x1a] & 0x80) != 0) ||
                        tick >= 2 && (crab.Angle != rom[at + 9] || crab.SpeedRaw != rom[at + 16]),
                        $"{where} visible {crab.Visible}/${rom[at + 0x1a]:x2}, state {(int)crab.State}/{rom[at + 4]}, wait {crab.Counter}/{rom[at + 6]}, " +
                        $"angle {crab.Angle}/{rom[at + 9]}, speed {crab.SpeedRaw}/{rom[at + 16]}, XY {crab.Position}/{xy}, HP {crab.Health}/{rom[at + 0x29]}.");
                    if (tick == 0) continue;
                    FailIf(crab.Animation.RemainingUpdates != rom[at + 0x20] ||
                        crab.ScentAttractionCounter != rom[at + 0x3d],
                        $"{where} HP {crab.Health}/{rom[at+0x29]}, animation {crab.Animation.RemainingUpdates}/{rom[at+0x20]}, var3d {crab.ScentAttractionCounter}/{rom[at+0x3d]}.");
                    if (poses.Add(crab.AnimationFrame))
                        CompareObjectPixels(game, rom, graphics, crab.CurrentDrawTexture, crab.Animation.CurrentOffset, at, where, tileBase: 0);
                }
            }
            Compare();
            app.Step(110, Vector2.Zero, batched: batched, afterUpdate: () =>
            {
                rom.AdvanceEnemies(start + ++tick);
                Compare();
            });
            session.Rooms.RuntimeState.SetField("wDisabledObjects", previousMask);
        }
        FailIf(poses.Count != 2, $"{game} $1a:$00 expected both crab frames.");

        // cross from another beach with both outgoing crabs still occupying their slots.
        if (ages) root.LoadDebugRoom(0, 0xc9);
        else root._seasonsGameplay!.LoadRoom(0xe5, 0);
        link.WarpTo(ages ? new(104, 20) : new(20, 40));
        Vector2 direction = ages ? Vector2.Up : Vector2.Left;
        var transitions = session.Transitions;
        for (int i = 0; i < 48 && !transitions.ScrollActive; i++) app.Step(1, direction);
        FailIf(!transitions.ScrollActive || session.Rooms.CurrentRoom.Id != cases[0].Room ||
            entities.OutgoingEntities<SandCrabCharacter>().Count != count,
            $"{game} beach scroll at {link.Position} must retain both outgoing $1a:$00 actors.");
        var incoming = entities.Entities<SandCrabCharacter>();
        FailIf(incoming.Count != count, $"{game} expected two incoming $1a:$00 actors.");
        // isolate the ROM dispatch gate with two newly allocated enemies behind the outgoing pair.
        var scroll = SharedNativeEnemyReference(session.Rooms, link, 0x1a);
        const int first = 0xd280, stride = 0x100;
        scroll.BeginScroll();
        for (int i = 0; i < count; i++)
        {
            int at = first + i * stride;
            scroll[at] = 1;
            scroll[at + 1] = 0x1a;
            scroll[at + 11] = 40;
            scroll[at + 13] = 104;
        }
        for (int i = 0; i < count; i++)
            FailIf(incoming[i].Health != scroll[first + i * stride + 0x29] || !incoming[i].InitializationPending,
                $"{game}: a newly allocated beach enemy must not publish loaded HP before its state-zero visit.");
        int frame = 0;
        void CompareDispatch()
        {
            scroll.AdvanceEnemies(++frame);
            for (int i = 0; i < count; i++)
            {
                int at = first + i * stride;
                FailIf((int)incoming[i].State != scroll[at + 4] || incoming[i].Health != scroll[at + 0x29] || incoming[i].Visible != ((scroll[at + 0x1a] & 0x80) != 0),
                    $"{game} scroll update {frame} crab {i} state {(int)incoming[i].State}/{scroll[at + 4]}.");
            }
        }
        app.Step(transitions.ScrollTotalFrames, Vector2.Zero, batched: batched, afterUpdate: CompareDispatch);
        FailIf(transitions.ScrollActive || scroll.RandomCalls != count || entities.OutgoingEntities<SandCrabCharacter>().Count != 0,
            $"{game} $1a:$00 must defer route selection during scroll.");
        scroll.FinishScroll();
        scroll[0xcd00] = 1;
        app.Step(1, Vector2.Zero, afterUpdate: CompareDispatch);
        FailIf(scroll.RandomCalls != 2 * count, $"{game} first normal update must choose both $1a:$00 routes.");
    }
}

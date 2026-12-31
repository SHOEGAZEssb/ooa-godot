namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateLeeverAndLynelRoomsRom()
    {
        WithGameplayCheckpoint(OracleGame.Ages, (root, batched) =>
            CheckLeeverAndLynelRoom(root, batched, 0x10, 0x5a19, 0x0b, 2));
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            CheckLeeverAndLynelRoom(root, batched, 0x0a, 0x693d, 0x0d, 2);
            // $29 falls through to $28's Leever after two Tektites. Keep both in the RNG walk.
            CheckLeeverAndLynelRoom(root, batched, 0x29, 0x69f6, 0x0b, 3, firstSlot: 2);
        });
    }

    private static void CheckLeeverAndLynelRoom(FrontendValidationRoot root, bool batched,
        int room, int stream, int id, int count, int firstSlot = 0)
    {
        const int warp = 0xf0, rng1 = 0xff94, rng2 = 0xff95;
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var entities = session.Entities;
        var link = root._scene.Player;
        var game = rooms.SaveData.Game;
        bool ages = game == OracleGame.Ages, lynels = id == 0x0d;
        string context = $"{game} $0:${room:x2} ENEMY ${id:x2}:$01 batch={batched}";
        entities.ClearRecentEnemyDefeats();
        if (ages) root.LoadDebugRoom(0, room);
        else root._seasonsGameplay!.LoadRoom(room, 0, spawn: false);
        link.WarpTo(new(80, 72));
        link.Face(Vector2I.Right);
        var seed = entities.Random.CaptureState() with { Rng1 = 0x37, Rng2 = 0x0d };
        entities.Random.RestoreState(seed);
        entities.LoadRoom(0, rooms.CurrentRoom, EnemyPlacementContext.FromWarpDestination(warp));
        var rom = SharedNativeEnemyReference(rooms, link, id);
        rom[rng1] = seed.Rng1;
        rom[rng2] = seed.Rng2;
        if (ages) rom[0xcc05] = 2;
        rom[0xcc32] = 0;
        rom[0xcc4a] = warp;
        rom[0xcd00] = 0;
        rom.GeneratePlacementBuffer();
        rom.ParseObjectAddress(stream);
        rom[0xcd00] = 1;
        rom[0xcbca] = 0;
        rom[0xd008] = 1;
        rom[0xd009] = 8;
        rom.InitializeWalkingAnimation();

        // load the native object sheet at tile zero, independent of the imported sprite.
        var graphics = new LinkCollisionRom(game: game);
        graphics.Call(ages ? 0x050b : 0x04e7, bank: 0, accumulator: 0x0f);
        graphics.Call(ages ? 0x0672 : 0x064e, speed: 31, angle: lynels ? 0xea : 0x1a,
            bank: 0, objectPage: 0x80, objectOffset: 0,
            dataAddress: lynels ? 0x51fe : ages ? 0x67e0 : 0x6780, restoresBank: false);
        var poses = new HashSet<(int Animation, int Frame)>();
        int tick = 0, start = rooms.SaveData.ReadField("wPlaytimeCounter"), firstBeam = 0;
        bool chased = false, sank = false, resurfaced = false;
        var app = new ApplicationValidationFixture(root);
        foreach (var movement in new[] { Vector2.Right, Vector2.Zero })
            app.Step(1, movement, batched: batched, afterUpdate: () =>
            {
                rom.UpdateCombatFrame(start + ++tick, movement == Vector2.Right ? 0x10 : 0);
                FailIf(link.PrecisePosition != Position(0xd000), $"{context} update {tick} Link movement differs.");
                Compare();
            });

        // hold the target and suppress contact while the AI finishes its first cycle.
        link.BeginCutsceneControl();
        entities.DisableLinkCollisionsAndMenu();
        rom[0xcbca] = 1;
        void AdvanceHostiles()
        {
            rom.AdvanceEnemies(start + ++tick);
            rom.AdvanceParts();
            Compare();
        }
        app.Step(lynels ? 160 : 400, Vector2.Zero, batched: batched, afterUpdate: AdvanceHostiles);
        int target = 0xd080 + firstSlot * 256;
        while (!lynels && rom[target + 4] != 0x0a && tick < 800)
            app.Step(1, Vector2.Zero, afterUpdate: AdvanceHostiles);
        link.EndCutsceneControl();
        entities.EnableLinkCollisionsAndMenu();
        FailIf(lynels ? firstBeam == 0 || firstBeam == tick : !chased || !sank || !resurfaced,
            $"{context} incomplete cycle, beam={firstBeam}, chase={chased}, sink={sank}, re-entry={resurfaced}.");
        if (!lynels)
            CheckLeeverBump(app, entities, link, rom, firstSlot, start + tick, ages, batched);

        Vector2 Position(int at) => new Vector2(rom.Word(at + 12), rom.Word(at + 10)) / 256;

        void Compare()
        {
            FailIf(entities.FrameCounter != ((start + tick) & 0xff),
                $"{context} update {tick} frame {entities.FrameCounter}/{(start + tick) & 0xff}.");
            var rng = entities.Random.CaptureState();
            FailIf(entities.RoomEnemyCount != count || rom[0xcdd1] != count ||
                rng.Calls - seed.Calls != rom.RandomCalls || rng.Rng1 != rom[rng1] || rng.Rng2 != rom[rng2],
                $"{context} update {tick} count {entities.RoomEnemyCount}/{rom[0xcdd1]}, RNG {rng.Calls - seed.Calls}/{rom.RandomCalls}.");
            for (int slot = firstSlot; slot < count; slot++)
            {
                int at = 0xd080 + slot * 256;
                string where = $"{context} update {tick} slot {slot}";
                var actor = entities.EnemySlots.At(slot)?.PresentationNode as EnemyCharacter;
                var (state, counter, record) = actor switch
                {
                    LeeverCharacter l => ((int)l.State, l.Counter, l.Record),
                    LynelCharacter l => (l.State, l.Counter, l.Record),
                    _ => throw new InvalidOperationException($"{where} missing actor.")
                };
                FailIf(rom[at] == 0 || rom[at + 1] != id || rom[at + 2] != 1 ||
                    record.Id != id || record.SubId != 1 || record.AssetRoot != rooms.AssetRoot ||
                    state != rom[at + 4] || counter != rom[at + 6] || actor.Position != Position(at) ||
                    actor.Health != rom[at + 0x29] || actor.Visible != ((rom[at + 0x1a] & 0x80) != 0) ||
                    actor.CollisionEnabled != ((rom[at + 0x24] & 0x80) != 0),
                    $"{where} state {state}/{rom[at+4]}, counter {counter}/{rom[at+6]}, XY {actor.Position}/{Position(at)}.");
                if (actor is LeeverCharacter leever && slot == firstSlot)
                {
                    chased |= leever.State == LeeverState.Chasing;
                    sank |= chased && leever.State == LeeverState.Sinking;
                    resurfaced |= sank && leever.State == LeeverState.Emerging;
                }
                if (actor is LynelCharacter { InitializationPending: false })
                {
                    var captured = TasObjectSlots.Capture(root._gameplaySession!, link, true).Slots["enemy"][slot];
                    FailIf(!captured.fields.TryGetValue("stun_counter", out var actual) ||
                        actual is not int stun || stun != rom[at + 0x2e], $"{where}: native Lynel stun counter differs.");
                }
                if (!actor.Visible) continue;
                FailIf(actor.AnimationParameter != rom[at + 0x21] || actor.Animation.RemainingUpdates != rom[at + 0x20],
                    $"{where} animation parameter or frame timing differs.");
                if (poses.Add((actor.AnimationIndex, actor.AnimationFrame)))
                    CompareObjectPixels(game, rom, graphics, actor.CurrentDrawTexture, actor.Animation.CurrentOffset,
                        at, where, tileBase: lynels ? 0 : 14);
            }
            if (!lynels) return;
            for (int slot = 0; slot < PartSlotPool.Capacity; slot++)
            {
                int at = 0xd0c0 + slot * 256;
                var beam = entities.PartSlots.Resolve(slot)?.Node as LynelBeamRoomEntity;
                FailIf((beam != null) != (rom[at] != 0 && rom[at + 1] == 0x1b) ||
                    beam != null && (beam.State != rom[at + 4] || beam.Angle != rom[at + 9] ||
                        beam.Position != Position(at) || beam.Palette != (rom[at + 0x1c] & 7)),
                    $"{context} update {tick} PART $1b slot {slot} state {beam?.State}/{rom[at+4]}, XY {beam?.Position}/{Position(at)}, palette {beam?.Palette}/{rom[at+0x1c] & 7}.");
                if (beam != null && firstBeam == 0) firstBeam = tick;
            }
        }
    }

    private static void CheckLeeverBump(ApplicationValidationFixture app, RoomEntityManager entities,
        Player link, BraceletRom rom, int slot, int start, bool ages, bool batched)
    {
        // collision column $0c is the Ages shovel and the Seasons rod. Hold the
        // chasing target still through impact, then release the pending hit.
        int at = 0xd080 + slot * 256;
        int treasure = ages ? TreasureId.Shovel : TreasureId.RodOfSeasons;
        int item = ages ? ItemId.Shovel : ItemId.RodOfSeasons;
        var target = (LeeverCharacter)entities.EnemySlots.At(slot)!.PresentationNode!;
        FailIf(target.State != LeeverState.Chasing, $"ITEM ${item:x2} needs a surfaced Leever.");
        link.Inventory.GiveTreasure(treasure, ages ? 0 : 7);
        link.Inventory.EquipA(treasure);
        link.WarpTo(new(72, 80));
        link.Face(Vector2I.Up);
        target.Position = new(72, 64);
        rom.Word(0xd00a, 80 << 8);
        rom.Word(0xd00c, 72 << 8);
        rom[0xd008] = rom[0xd009] = 0;
        rom.Word(at + 10, 64 << 8);
        rom.Word(at + 12, 72 << 8);
        rom[0xcbca] = 0;
        entities.RuntimeState.SetField("wDisabledObjects", rom[0xcc8a] = 4);
        int update = 0;
        void Step(int count, bool press = false) => app.Step(count, Vector2.Zero,
            held: press ? ["attack"] : [], pressed: press ? ["attack"] : [], batched: batched, afterUpdate: () =>
            {
                rom[0xcc00] = (byte)(start + ++update);
                rom.Update(item: item, held: press, pressed: press, updateEnemies: true);
                rom.CheckEnemyAndPartCollisions();
                FailIf(target.Health != rom[at + 0x29] || target.NativeHitPending != ((rom[at + 0x2a] & 0x80) != 0) ||
                    target.InvincibilityCounter != unchecked((sbyte)rom[at + 0x2b]) ||
                    target.KnockbackAngle != rom[at + 0x2c] || target.KnockbackCounter != rom[at + 0x2d] ||
                    target.Counter != rom[at + 6] || !ages && entities.RuntimeState.ReadWramByte(0xd62a) != rom[0xd62a],
                    $"ITEM ${item:x2} Leever update {update} pending {target.NativeHitPending}/${rom[at+0x2a]:x2}, inv {target.InvincibilityCounter}/{(sbyte)rom[at+0x2b]}, recoil {target.KnockbackCounter}/{rom[at+0x2d]} angle {target.KnockbackAngle}/{rom[at+0x2c]}, contact ${entities.RuntimeState.ReadWramByte(0xd62a):x2}/${rom[0xd62a]:x2}.");
            });
        Step(1, press: true);
        while (rom[at + 0x2a] != 0x8c && update < 12) Step(1);
        FailIf(rom[at + 0x2a] != 0x8c || target.Health != 4 || target.KnockbackCounter != 11,
            $"ITEM ${item:x2} must bump ENEMY $0b:$01 without damage.");
        entities.RuntimeState.SetField("wDisabledObjects", rom[0xcc8a] = 0);
        Step(2);
    }
}

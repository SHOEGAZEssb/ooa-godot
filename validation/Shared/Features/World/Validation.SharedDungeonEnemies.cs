namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedFloormasterDeathHeightRom()
    {
        foreach (var (game,group,room,dungeon) in new[] { (OracleGame.Ages,5,0xa7,7), (OracleGame.Seasons,4,0x17,1), (OracleGame.Seasons,5,0x94,9) })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(group, room);
                else root._seasonsGameplay!.DebugTravel(group, room);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                var app = new ApplicationValidationFixture(root);
                var parent = world.EntityAdapters<FloormasterRoomEntity>().Single();
                player.WarpTo(new(120, 88));
                player.BeginCutsceneControl(); world.DisableLinkCollisionsAndMenu();
                player.Inventory.EquipA(0); player.Inventory.EquipB(0);
                FloormasterRoomEntity? target = null;
                for (int visit = 0; visit < 200 && target is null; visit++)
                {
                    app.Step(1, Vector2.Zero, batched: batched);
                    target = world.EntityAdapters<FloormasterRoomEntity>().FirstOrDefault(actor =>
                        actor.Node is FloormasterCharacter { State: 11, ZFixed: < 0 });
                }
                FailIf(target is null, $"{game}: a naturally spawned chasing hand must be airborne.");
                var hand = (FloormasterCharacter)target!.Node;
                var controller = (FloormasterCharacter)parent.Node;
                if(dungeon==9)FailIf(hand.Record.SubId!=3||hand.Speed!=FloormasterDatabase.For(rooms.AssetRoot).FastSpeed,
                    "Onox Castle native XH $20 must select the fast Floormaster subtype $03.");
                foreach (var actor in world.EntityAdapters<IRoomEntity>().Where(actor =>
                    actor != parent && actor != target).ToArray())
                    world.RetireEntity(actor);

                // Stage the same native NO_HEALTH visit on both owners. ZL
                // is intentionally nonzero: enemyCreateDeathPuff copies ZH
                // (as well as XH/YH), not the low fractional bytes.
                hand.ZFixed = (-6 << 8) | 0x40;
                FailIf(!hand.TakeSwordHit(hand.Position.Floor() - Vector2.Right, hand.Health) ||
                    !hand.ConsumeNativeHitStatus(),
                    $"{game}: declare the native NO_HEALTH visit after a lethal zero-recoil contact.");
                var native = SharedNativeEnemyReference(rooms, player, EnemyId.Floormaster);
                native.LoadDungeon(dungeon);
                int parentAt = 0xd080 + parent.Slot * 256, handAt = 0xd080 + target.Slot * 256;
                native[parentAt] = 0x11; native[parentAt + 1] = EnemyId.Floormaster;
                native[parentAt + 4] = (byte)controller.State;
                native[parentAt + 6] = (byte)controller.Counter;
                native[parentAt + 0x29] = (byte)controller.Health;
                native[parentAt + 0x30] = (byte)controller.LiveChildren;
                native[parentAt + 0x33] = (byte)controller.RemainingChildren;
                native[parentAt + 0x34] = (byte)controller.ChildSubId;
                // the source's uncounted child allocation leaves enabled=1.
                world.EnemySlots.PublishNativeEnabled(target.Slot, 1);
                native[handAt] = 1; native[handAt + 1] = EnemyId.Floormaster;
                native[handAt + 2] = (byte)hand.Record.SubId;
                native[handAt + 4] = (byte)hand.State;
                native.Word(handAt + 0x16, parentAt);
                native.Word(handAt + 0x0a, (int)(hand.Position.Y * 256));
                native.Word(handAt + 0x0c, (int)(hand.Position.X * 256));
                native.Word(handAt + 0x0e, hand.ZFixed);
                native[handAt + 0x29] = 0;
                native[handAt + 0x2b] = unchecked((byte)hand.InvincibilityCounter);
                native.SetNativeByte(rooms.RuntimeState.FieldAddress("wScrollMode"), 1);
                var seed = world.Random.CaptureState();
                native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;
                app.Step(1, Vector2.Zero, batched: batched);
                native.AdvanceEnemies(world.FrameCounter);
                native.AdvanceParts();
                var puffOwner = world.EntityAdapters<DeathPuffRoomEntity>().SingleOrDefault();
                FailIf(puffOwner is null, $"{game}: native uncounted Floormaster death must allocate a puff.");
                var puff = (EnemyDeathPuffEffect)puffOwner!.Node;
                int at = 0xd0c0 + world.PartSlots.RequireIndex(puffOwner) * 256;
                FailIf(world.PartSlots.ReadPublishedEnabled(puffOwner) != native[at] ||
                    native[at + 1] != PartId.EnemyDestroyed || native[at + 2] != EnemyId.Floormaster ||
                    puff.NativeState != native[at + 4] ||
                    puff.NativeAnimationCounter != native[at + 0x20] ||
                    puff.Visible != ((native[at + 0x1a] & 0x80) != 0) ||
                    native.Word(at + 0x0e) != 0xfa00 || puff.ZHigh != unchecked((sbyte)native[at + 0x0f]) ||
                    puff.Position != new Vector2(native.Word(at + 0x0c), native.Word(at + 0x0a)) / 256,
                    $"{game}: death puff must preserve native high XYZ, including ZH -6.");
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedMoldormRom() => CompareDungeonEnemy(EnemyId.Moldorm);
    [Godot.IgnoreMember]
    private void ValidateSharedWhispRom() => CompareDungeonEnemy(EnemyId.Whisp);
    [Godot.IgnoreMember]
    private void ValidateSharedPeahatRom() => CompareDungeonEnemy(EnemyId.Peahat);
    [Godot.IgnoreMember]
    private void ValidateSharedArmMimicRom() => CompareDungeonEnemy(EnemyId.ArmMimic);

    [Godot.IgnoreMember]
    private void ValidateSharedArmMimicScrollRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
            CheckDungeonScroll(root, batched, 4, 0x49, 0x4a, EnemyId.ArmMimic, EnemyId.Whisp, 3, 1, 5));
        WithGameplayCheckpoint(OracleGame.Ages, (root, batched) =>
            CheckDungeonScroll(root, batched, 4, 0x59, 0x58, EnemyId.ArmMimic, EnemyId.Moldorm, 2, 2, 9));
    }

    [Godot.IgnoreMember]
    private void ValidateSharedDarkRoomScrollRom()
    {
        foreach (var game in new[] { OracleGame.Seasons, OracleGame.Ages })
        WithGameplayCheckpoint(game, (root, batched) =>
        {
            bool ages = game == OracleGame.Ages;
            int group = ages ? 5 : 4, dark = ages ? 0xa8 : 0x6a, bright = ages ? 0xaa : 0x6b;
            var session = root._gameplaySession!;
            var rooms = session.Rooms;
            var transitions = session.Transitions;
            var link = root._scene.Player;
            var app = new ApplicationValidationFixture(root);
            if (ages) root.LoadDebugRoom(group, bright);
            else
            {
                // the defeated miniboss leaves the east shutter open for the return trip.
                rooms.SaveData.SetRoomFlag(group, dark, OracleSaveData.RoomFlag80);
                root._seasonsGameplay!.DebugTravel(group, bright);
            }
            var graphics = new ScreenTransitionGraphicsDatabase(rooms.AssetRoot);
            int Unique(OracleRoomData room) => graphics.ForTileset(room.TilesetId, room.TilesetStateModifier).Unique;
            var entry = ages ? Vector2I.Up : Vector2I.Left;
            var floor = new Vector2I(56, 24);
            Color initial = default;
            foreach (bool entering in new[] { true, false })
            {
                var source = rooms.CurrentRoom;
                int destination = entering ? dark : bright;
                var direction = entering ? entry : -entry;
                bool partial = !ages && !entering && batched;
                if (partial)
                {
                    var inventory = root._seasonsGameplay!.Inventory;
                    inventory.GiveTreasure(TreasureId.SeedSatchel, 1);
                    inventory.GiveTreasure(TreasureId.EmberSeeds, 0x10);
                    inventory.EquipA(TreasureId.SeedSatchel);
                    var torch = session.Entities.Entities<LightableTorchRoomEntity>().First();
                    link.WarpTo(torch.Position + Vector2.Down * 16);
                    link.Face(Vector2I.Up);
                    app.StepLogicalUpdates(2, Vector2.Zero);
                    app.StepLogicalUpdates(1, Vector2.Zero, ["attack"], ["attack"]);
                    app.StepLogicalUpdates(48, Vector2.Zero);
                    FailIf(source.TemporaryBackgroundPaletteOffset != -9 || source.Layout[torch.PackedPosition] != 9,
                        $"Expected one lit torch in $4:6a, offset {source.TemporaryBackgroundPaletteOffset}.");
                }
                link.WarpTo(ages ? new(120, entering ? 24 : 152) : new(entering ? 24 : 216, 88));
                link.Face(direction);
                for (int tick = 0; tick < 48 && !transitions.ScrollActive; tick++) app.StepLogicalUpdates(1, direction);
                string route = $"{game} ${group}:{source.Id:x2} to ${destination:x2}, batched={batched}";
                var target = rooms.CurrentRoom;
                FailIf(!transitions.ScrollActive || target.Id != destination ||
                    !session.Entities.OutgoingEntities<Node2D>().Any(), $"{route} failed at {link.Position}.");
                var rom = new ScrollRom(true, OracleObjectMath.StrictCardinalDirectionIndex(direction),
                    (int)(link.PrecisePosition.X * 256), (int)(link.PrecisePosition.Y * 256),
                    Unique(target), Unique(source), game);
                rom[ages ? 0xcc2d : 0xcc49] = (byte)group;
                rom[ages ? 0xcc30 : 0xcc4c] = (byte)destination;
                rom[ages ? 0xcc39 : 0xcc55] = (byte)(ages ? 8 : 4);
                rom.SeedDungeonPalette(entering ? 0 : partial ? -9 : -16);
                // stage residual shake across state 3 and the palette wait.
                session.Entities.SetScreenShake(7, 13, 0);
                rom[0xcd18] = 7;
                rom[0xcd19] = 13;
                // $5:a8 loads ENEMY $17:$01. Stage the same state-zero caller
                // independently in both native dispatchers during the scroll.
                var ghost = SharedNativeEnemyReference(rooms, link, EnemyId.Ghini);
                ghost.BeginScroll();
                ghost[0xd080] = 1;
                ghost[0xd081] = 0x17;
                ghost[0xd082] = 1;
                ghost[0xd08b] = 56;
                ghost[0xd08d] = 88;
                int last = transitions.ScrollTotalFrames, tickIndex = 0;
                var common = source.ResolveBackgroundPaletteColor(0, 1);
                Color Sample(OracleRoomData room)
                {
                    // dummy textures can retain the first upload. Inspect the published
                    // RGBA buffer without triggering a redraw that could mask stale pixels.
                    byte[] pixels = SomariaPrivate<byte[]>(room, "_renderPixels");
                    int at = (floor.Y * room.Width + floor.X) * 4;
                    return Color.Color8(pixels[at], pixels[at + 1], pixels[at + 2]);
                }
                if (entering) initial = Sample(source);
                FailIf((source.GetBackgroundAttribute(7, 3) & 7) < 2 || initial.V < 0.1f,
                    $"{route} expected a coloured floor sample, got {initial}.");
                app.StepLogicalUpdates(last + 18, Vector2.Zero, batched: batched, afterUpdate: () =>
                {
                    tickIndex++;
                    rom.AdvancePaletteThread();
                    if (rom[0xcd04] != 2) rom.Update();
                    if (entering && tickIndex <= last)
                    {
                        ghost.AdvanceEnemies(session.Entities.FrameCounter);
                        var ghosts = session.Entities.Entities<GhiniCharacter>();
                        FailIf(ghost[0xd084] != 8 || ghost[0xd086] != 60 || ghost[0xd09a] != 0xc1 ||
                            ages && (ghosts.Count == 0 || ghosts.Any(g => !g.Visible ||
                                (int)g.State != ghost[0xd084] || g.Counter != ghost[0xd086])),
                            $"{route} update {tickIndex} Ghini preload {ghosts.Count}, native state {ghost[0xd084]}, " +
                            $"counter {ghost[0xd086]}, visibility ${ghost[0xd09a]:x2}.");
                    }
                    int offset = rom.DungeonPaletteOffset;
                    string where = $"{route} update {tickIndex}/{last}";
                    if (tickIndex <= last + 1)
                        FailIf(session.Entities.ScreenShakeCounter != rom[0xcd18] ||
                            session.Entities.HorizontalScreenShakeCounter != rom[0xcd19],
                            $"{where} shake counters differ from {rom[0xcd18]},{rom[0xcd19]}.");
                    FailIf(transitions.ScrollActive != (rom[0xcd04] != 2) ||
                        tickIndex <= last && (rooms.RuntimeState.ReadField("wScreenTransitionState") != rom[0xcd04] ||
                            rooms.RuntimeState.ReadField("wScreenTransitionState2") != rom[0xcd05] ||
                            rooms.RuntimeState.ReadField("wScreenTransitionState3") != rom[0xcd06]) ||
                        transitions.NativePaletteThreadMode != rom[0xc4ab] ||
                        (target.TemporaryBackgroundPaletteOffset ?? 0) != offset ||
                        target.ResolveBackgroundPaletteColor(0, 1) != common,
                        $"{where} phase {rom[0xcd04]}:{rom[0xcd05]}, mode {transitions.NativePaletteThreadMode}/{rom[0xc4ab]}, " +
                        $"offset {target.TemporaryBackgroundPaletteOffset}/{offset}.");
                    if (transitions.ScrollActive || !entering)
                    {
                        Color expected = BackgroundPaletteState.OffsetGbcColor(initial, offset);
                        bool Matches(Color pixel) => Math.Abs(pixel.R - expected.R) < 0.01f &&
                            Math.Abs(pixel.G - expected.G) < 0.01f && Math.Abs(pixel.B - expected.B) < 0.01f;
                        FailIf(transitions.ScrollActive && !Matches(Sample(source)) || !Matches(Sample(target)),
                            $"{where} floor {Sample(source)}/{Sample(target)}, expected {expected}.");
                    }
                });
                FailIf(transitions.ScrollActive || rom[0xc4ab] != 0 || rom.DungeonPaletteOffset != (entering ? -16 : ages ? -1 : 0),
                    $"{route} incomplete palette handoff.");
            }
        });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedEnemyScrollOrderRom()
    {
        WithGameplayCheckpoint(OracleGame.Ages, (root, batched) =>
            CheckDungeonScroll(root, batched, 5, 0x22, 0x23, EnemyId.WaterTektite, EnemyId.Whisp, 3, 2, 10));
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
            CheckDungeonScroll(root, batched, 4, 0x57, 0x56, EnemyId.Moldorm, EnemyId.Moldorm, 2, 0, 7));
    }

    private static void CheckDungeonScroll(FrontendValidationRoot root, bool batched, int group, int source,
        int destination, int firstId, int secondId, int firstCount, int secondCount, int firstDraws)
    {
        var game = root._gameplaySession!.Rooms.SaveData.Game;
        bool ages = game == OracleGame.Ages;
        if (ages) root.LoadDebugRoom(group, source);
        else root._seasonsGameplay!.DebugTravel(group, source);
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var entities = session.Entities;
        var link = root._scene.Player;
        var direction = source > destination ? Vector2I.Left : Vector2I.Right;
        string context = $"{game} ${group}:{destination:x2} enemy scroll, batched={batched}";
        FailIf(!rooms.TryGetNeighbor(direction, out int neighbor) || neighbor != destination,
            $"{context}: unexpected floor neighbor ${neighbor:x2}.");

        // Isolate incoming slots. Use the actual dungeon object pointers and
        // seed before generating the placement buffer in either implementation.
        entities.Clear();
        link.WarpTo(direction == Vector2I.Left ? new(6, 88) : new(234, 104));
        link.Face(direction);
        var native = SharedNativeEnemyReference(rooms, link, firstId);
        int properties = ages ? 0xfdd4b : 0xfdd71;
        if (secondId != firstId)
            native.SetResidentObjectGraphics(2, ValidationRom.LoadCleanUs(game).Span[properties + secondId * 4]);
        var seed = entities.Random.CaptureState() with { Rng1 = 0x15, Rng2 = 0x13 };
        entities.Random.RestoreState(seed);
        native[0xff94] = seed.Rng1;
        native[0xff95] = seed.Rng2;
        session.Transitions.BeginValidationScroll(link, direction, destination);
        native.BeginScroll();
        native.CopyRoom(rooms.CurrentRoom);
        native[0xcc30] = (byte)destination;
        native[0xcc39] = (byte)rooms.CurrentDungeonIndex;
        if (ages) native[0xcc05] = 2; // Enable ordinary object pointers.
        native[0xcd02] = native[0xd008] = (byte)OracleObjectMath.StrictCardinalDirectionIndex(direction);
        native.GeneratePlacementBuffer();
        native.ParseObjectAddress(NativeObjectStreamDatabase.For(rooms.AssetRoot).Root(group, destination));
        int beforePreload = native.RandomCalls;
        int tick = 0;
        Compare();
        new ApplicationValidationFixture(root).Step(3, Vector2.Zero, batched: batched, afterUpdate: () =>
        {
            tick++;
            native.AdvanceEnemies(entities.FrameCounter);
            Compare();
        });

        void Compare()
        {
            var rng = entities.Random.CaptureState();
            FailIf(!session.Transitions.ScrollActive || rng.Calls - seed.Calls != native.RandomCalls ||
                rng.Rng1 != native[0xff94] || rng.Rng2 != native[0xff95],
                $"{context} update {tick}: RNG draws {rng.Calls - seed.Calls}/{native.RandomCalls}, " +
                $"bytes ${rng.Rng1:x2},${rng.Rng2:x2}/${native[0xff94]:x2},${native[0xff95]:x2}.");
            int first = 0, second = 0;
            for (int slot = 0; slot < EnemySlotPool.Capacity; slot++)
            {
                int at = 0xd080 + slot * 256;
                var actor = entities.EnemySlots.Resolve(slot)?.Node;
                string where = $"{context} update {tick} slot ${slot:x2}";
                FailIf((actor is null) != (native[at] == 0), $"{where}: allocation differs.");
                if (actor is null) continue;
                int state = native[at + 4];
                var position = new Vector2(native[at + 13], native[at + 11]);
                FailIf(actor.Position != position, $"{where}: position {actor.Position}/{position}.");
                switch (actor)
                {
                    case WaterTektiteCharacter swimmer:
                        first++;
                        FailIf(native[at + 1] != EnemyId.WaterTektite || swimmer.State != state ||
                            swimmer.Angle != native[at + 9] || swimmer.Counter != native[at + 6],
                            $"{where}: swimmer state {swimmer.State}/{state}, angle {swimmer.Angle}/{native[at + 9]}.");
                        break;
                    case ArmMimicCharacter mimic:
                        first++;
                        FailIf(native[at + 1] != EnemyId.ArmMimic || mimic.Initialized != (state == 8) ||
                            mimic.Visible != mimic.Initialized || mimic.Direction != native[at + 0x30],
                            $"{where}: mimic state {state}, direction {mimic.Direction}/{native[at + 0x30]}.");
                        break;
                    case WhispCharacter whisp:
                        // In Seasons the Whisp takes var3d and its angle before
                        // the three mimics. An early mimic draw changes the angle.
                        second++;
                        FailIf(native[at + 1] != EnemyId.Whisp || whisp.Initialized != (state == 8) ||
                            whisp.Angle != native[at + 9], $"{where}: Whisp angle {whisp.Angle}/{native[at + 9]}.");
                        break;
                    case MoldormSpawnerCharacter spawner:
                        if (firstId == EnemyId.Moldorm) first++; else second++;
                        FailIf(native[at + 1] != EnemyId.Moldorm || spawner.State != state, $"{where}: Moldorm spawner state {state}.");
                        break;
                    case MoldormCharacter head:
                        if (firstId == EnemyId.Moldorm) first++; else second++;
                        FailIf(native[at + 1] != EnemyId.Moldorm || native[at + 2] != 1 || head.State != state, $"{where}: Moldorm head state {head.State}/{state}.");
                        break;
                    case MoldormTailCharacter tail:
                        FailIf(tail.SubId != native[at + 2] || tail.State != state, $"{where}: Moldorm tail state {tail.State}/{state}.");
                        break;
                    default: throw new InvalidOperationException($"{where}: unexpected {actor.GetType().Name}.");
                }
            }
            // The second Moldorm head takes a page already visited in this pass.
            int expected = tick == 0 ? 0 : firstDraws + (tick >= 2 && secondId == EnemyId.Moldorm ? 1 : 0);
            FailIf(first != firstCount || second != secondCount ||
                native.RandomCalls - beforePreload != expected,
                $"{context} update {tick}: counts {first}/{second}, expected {expected} initialization draws, " +
                $"got {native.RandomCalls - beforePreload}.");
        }
    }

    private void CompareDungeonEnemy(byte id)
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            foreach (byte subId in id == EnemyId.Peahat && game == OracleGame.Seasons ? new byte[] { 0, 1 } : new byte[] { 0 })
            WithGameplayCheckpoint(game, (root, batched) => CheckDungeonEnemy(root, game, batched, id, subId));
    }

    private static void CheckDungeonEnemy(FrontendValidationRoot root, OracleGame game, bool batched, byte id, byte subId)
    {
        if (game == OracleGame.Ages) root.LoadDebugRoom(4, 0x91);
        else root._seasonsGameplay!.DebugTravel(4, id switch
        {
            EnemyId.Moldorm => 0x56, EnemyId.Peahat => 0x57, _ => 0x4a
        });
        var rooms = root._gameplaySession!.Rooms;
        var entities = root._gameplaySession.Entities;
        var room = rooms.CurrentRoom;
        var link = root._scene.Player;
        var app = new ApplicationValidationFixture(root);
        entities.Clear();
        entities.AddEntity(new ProjectileMotionContactSuppression());
        EnemyPlacementReservations.BeginRoomParse(rooms.RuntimeState);
        link.WarpTo(new(120, 136));
        string context = $"{game} ENEMY ${id:x2}:${subId:x2} batched={batched}";
        var seed = entities.Random.CaptureState();
        var native = SharedNativeEnemyReference(rooms, link, id);
        native[0xff94] = seed.Rng1;
        native[0xff95] = seed.Rng2;

        // both $4:56 spawners must be live before either runs. The second
        // head can reuse the first spawner's earlier page and miss this pass.
        // Isolate each other species at a fixed placement for motion tests.
        (byte Y, byte X)[] placements = id == EnemyId.Moldorm ? [(0x68, 0x78), (0x58, 0x98)] : [(0x58, 0x78)];
        List<byte> stream = [0xf7, 0];
        foreach (var (y, x) in placements)
        {
            stream.AddRange([id, subId, y, x]);
            var source = new RoomObjectRecord(rooms.ActiveGroup, room.Id, 0, RoomObjectKind.FixedEnemy,
                id, subId, 0, 1, y, x, room.GetPackedPosition(new(x, y)), 0xff) { SourceOverride = context };
            foreach (var actor in entities.PlaceRoomObject(source, room, EnemyPlacementContext.Unrestricted))
                entities.AddEntity(actor);
        }
        stream.Add(0xff);
        native.ParseObjectStream(stream.ToArray());
        const int first = 0xd080, pageSize = 0x100;
        int tick = 0, movingTails = 0, initialAngle = 0;
        bool turned = false, landed = false;
        void CompareSlots()
        {
            var rng = entities.Random.CaptureState();
            FailIf(entities.RoomEnemyCount != native[0xcdd1] || rng.Rng1 != native[0xff94] ||
                rng.Rng2 != native[0xff95] || rng.Calls - seed.Calls != native.RandomCalls,
                $"{context} update {tick}: count {entities.RoomEnemyCount}/{native[0xcdd1]}, " +
                $"RNG calls {rng.Calls - seed.Calls}/{native.RandomCalls}.");
            var captures = id is EnemyId.Moldorm or EnemyId.Peahat or EnemyId.Whisp or EnemyId.ArmMimic
                ? TasObjectSlots.Capture(root._gameplaySession!, link, true).Slots["enemy"] : null;
            for (int slot = 0; slot < EnemySlotPool.Capacity; slot++)
            {
                int at = first + slot * pageSize;
                var actor = entities.EnemySlots.Resolve(slot)?.Node;
                string where = $"{context} update {tick} slot ${slot:x2}";
                FailIf((actor is null) != (native[at] == 0), $"{where}: allocation differs.");
                if (actor is null) continue;
                if (actor is PeahatCharacter or WhispCharacter or ArmMimicCharacter)
                    FailIf(!entities.EnemySlots.NativeEnabledKnown(slot) || rooms.RuntimeState.ReadWramByte(at) != native[at],
                        $"{where}: actual parsed enemy enabled byte differs.");
                int state = native[at + 4], angle = native[at + 9], counter = native[at + 6];
                if (id is EnemyId.Moldorm or EnemyId.Whisp or EnemyId.Peahat or EnemyId.ArmMimic && actor is EnemyCharacter { InitializationPending:false,Visible:true })
                {
                    FailIf(!captures![slot].fields.TryGetValue("oam_flags",out var palette) || Convert.ToInt32(palette)!=native[at+0x1c],
                        $"{where}: actual shared enemy render palette {palette}/{native[at+0x1c]:x2}.");
                    if (id is EnemyId.Moldorm or EnemyId.Whisp or EnemyId.ArmMimic)
                        FailIf(!captures[slot].fields.TryGetValue("visible_flags",out var draw) || Convert.ToInt32(draw)!=native[at+0x1a],
                        $"{where}: actual common enemy draw flags {draw}/{native[at+0x1a]:x2}.");
                }
                var expected = new Vector2(native.Word(at + 12) / 256f, native.Word(at + 10) / 256f);
                var actual = actor.Position;
                int sub = subId;
                if (actor is MoldormCharacter or MoldormTailCharacter or MoldormSpawnerCharacter)
                {
                    var moldorm = (EnemyCharacter)actor;
                    var captured = captures![slot];
                    FailIf(!entities.EnemySlots.NativeEnabledKnown(slot) || rooms.RuntimeState.ReadWramByte(at) != native[at],
                        $"{where}: Moldorm spawner/head/tail actual enabled byte differs.");
                    var fields = new List<(string, int)> { ("enabled", 0), ("id", 1), ("subid", 2), ("state", 4) };
                    if (actor is MoldormCharacter head)
                    {
                        fields.AddRange([("counter1", 6), ("angle", 9), ("anim_counter", 0x20), ("anim_parameter", 0x21)]);
                        if (head.Tail1Slot >= 0) fields.Add(("var30", 0x30));
                        if (head.State == 9) fields.AddRange([("speed", 0x10), ("var33", 0x33)]);
                    }
                    else if (actor is MoldormTailCharacter)
                    {
                        FailIf(captured.fields["related_obj1"] is not int pointer || pointer != native.Word(at + 0x16),
                            $"{where}: Moldorm tail physical related-object pointer differs.");
                        fields.AddRange([("anim_counter", 0x20), ("anim_parameter", 0x21), ("var30", 0x30), ("var33", 0x33)]);
                    }
                    foreach (var (field, offset) in fields)
                        FailIf(!captured.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[at + offset],
                            $"{where}: Moldorm captured {field}={value}/{native[at + offset]}.");
                    FailIf(moldorm.Health != native[at + 0x29] ||
                        moldorm.InitializationPending != (native[at + 4] == 0),
                        $"{where}: Moldorm allocation and state-zero visit must publish health at the native slot: {moldorm.Health}/{native[at + 0x29]}.");
                }
                if (actor is ArmMimicCharacter or WhispCharacter)
                {
                    var initialized = (EnemyCharacter)actor;
                    FailIf(initialized.Health != native[at + 0x29] ||
                        initialized.InitializationPending != (native[at + 4] == 0),
                        $"{where}: native state-zero mimic/whisp health {initialized.Health}/{native[at + 0x29]}.");
                }
                if (actor is PeahatCharacter allocatedPeahat)
                    FailIf(allocatedPeahat.Health != native[at + 0x29] ||
                        allocatedPeahat.Visible != ((native[at + 0x1a] & 0x80) != 0) ||
                        allocatedPeahat.Animation.RemainingUpdates != native[at + 0x20] ||
                        allocatedPeahat.AnimationParameter != native[at + 0x21] ||
                        !allocatedPeahat.InitializationPending && allocatedPeahat.Animation.NativeAnimationPointer != native.Word(at + 0x22),
                        $"{where}: Peahat health/visibility/animation must match from initial allocation.");
                if (tick != 0)
                {
                    switch (actor)
                    {
                        case MoldormCharacter head:
                            sub = 1;
                            actual = head.NativeLogicalPosition;
                            FailIf(head.NativeSlot != slot || head.Record.AssetRoot != rooms.AssetRoot ||
                                head.Tail1Slot != native[at + 0x30] - (first >> 8) ||
                                head.Tail2Slot != native[at + 0x31] - (first >> 8) ||
                                head.State != state || head.TurnCounter != counter || head.Angle != angle ||
                                state == 9 && head.AngularSpeed != unchecked((sbyte)native[at + 0x33]),
                                $"{where}: head links {head.Tail1Slot}/{head.Tail2Slot}, state {head.State}/{state}, " +
                                $"counter {head.TurnCounter}/{counter}, angle {head.Angle}/{angle}.");
                            break;
                        case MoldormTailCharacter tail:
                            sub = tail.SubId;
                            FailIf(tail.NativeSlot != slot || tail.Record.AssetRoot != rooms.AssetRoot ||
                                native.Word(at + 0x16) != first + pageSize * tail.ParentSlot || tail.State != state ||
                                SomariaPrivate<int>(tail, "_index") != native[at + 0x30],
                                $"{where}: tail {sub} parent {tail.ParentSlot}/${native.Word(at + 0x16):x4}, state {tail.State}/{state}.");
                            if (state == 9)
                            {
                                var offsets = SomariaPrivate<byte[]>(tail, "_offsets");
                                for (int i = 0; i < offsets.Length; i++)
                                    FailIf(offsets[i] != native[at + 0x33 + i], $"{where}: tail {sub} buffer byte {i} differs.");
                                if (expected != new Vector2(120, 104) && expected != new Vector2(152, 88))
                                    movingTails |= 1 << slot;
                            }
                            break;
                        case WhispCharacter whisp:
                            FailIf(whisp.Record.AssetRoot != rooms.AssetRoot || whisp.TransformationState != state ||
                                whisp.Angle != angle || whisp.Counter1 != counter, $"{where}: Whisp state {state}, angle {whisp.Angle}/{angle}.");
                            if (tick == 1) initialAngle = angle;
                            turned |= angle != initialAngle;
                            break;
                        case PeahatCharacter peahat:
                            foreach (var (field, offset) in new[] { ("collision_type", 0x24), ("collision_mode", 0x25),
                                ("collision_radius_y", 0x26), ("collision_radius_x", 0x27), ("damage", 0x28), ("var3e", 0x3e), ("visible_flags", 0x1a), ("stun_counter", 0x2e) })
                                FailIf(captures![slot].fields[field] is not int raw || raw != native[at + offset],
                                    $"{where}: Peahat physical {field} differs from the original property loader/flight handler.");
                            FailIf(peahat.Record.AssetRoot != rooms.AssetRoot || peahat.Record.SubId != subId || (int)peahat.State != state ||
                                peahat.Counter != counter || peahat.ZFixed != unchecked((short)native.Word(at + 14)) ||
                                peahat.StunCounter != native[at + 0x2e] || peahat.SpeedZ != unchecked((short)native.Word(at + 0x14)) ||
                                peahat.CollisionMode != (native[at + 0x25] & 0x7f) ||
                                SomariaPrivate<int>(peahat, "_angle") != angle ||
                                peahat.NativeSpeed != native[at + 16],
                                $"{where}: Peahat state {(int)peahat.State}/{state}, counter {peahat.Counter}/{counter}, " +
                                $"height {peahat.ZHigh}/{unchecked((sbyte)native[at + 15])}, mode {peahat.CollisionMode}/{native[at+0x25] & 0x7f}, " +
                                $"angle {SomariaPrivate<int>(peahat, "_angle")}/{angle}, speed {SomariaPrivate<int>(peahat, "_speedRaw")}/{native[at + 16]}.");
                            landed |= tick > 1 && peahat.State == PeahatState.Stationary;
                            break;
                        case ArmMimicCharacter mimic:
                            FailIf(mimic.Record.AssetRoot != rooms.AssetRoot || !mimic.Initialized || state != 8 ||
                                mimic.Direction != native[at + 0x30] || tick > 1 && mimic.Angle != angle,
                                $"{where}: mimic direction {mimic.Direction}/{native[at + 0x30]}, angle {mimic.Angle}/{angle}.");
                            break;
                        default: throw new InvalidOperationException($"{where}: unexpected {actor.GetType().Name}.");
                    }
                }
                FailIf(native[at + 1] != id || native[at + 2] != sub || actual != expected,
                    $"{where}: subid {sub}/{native[at + 2]}, position {actual}/{expected}.");
            }
        }

        CompareSlots();
        void Step(int count, Vector2 direction) => app.Step(count, direction, batched: batched, afterUpdate: () =>
        {
            tick++;
            if (id == EnemyId.ArmMimic)
            {
                native.SetNativeByte(rooms.RuntimeState.FieldAddress("wLinkAngle"), (byte)link.LinkMovementAngle);
                native[0xd008] = (byte)OracleObjectMath.StrictCardinalDirectionIndex(link.FacingVector);
            }
            native.AdvanceEnemies(entities.FrameCounter);
            CompareSlots();
        });
        if (id == EnemyId.ArmMimic)
        {
            foreach (var direction in new[] { Vector2.Left, Vector2.Up, Vector2.Zero, Vector2.Right, Vector2.Down })
                Step(12, direction);
        }
        else
        {
            // a zero flight counter wraps through all 256 updates before landing.
            const int longestFlight = 2 + 127 + 256 + 128;
            Step(id == EnemyId.Peahat ? longestFlight + 1 : 160, Vector2.Zero);
        }
        FailIf(id == EnemyId.Moldorm && System.Numerics.BitOperations.PopCount((uint)movingTails) != 4 ||
            id == EnemyId.Peahat && !landed || id == EnemyId.Whisp && !turned,
            $"{context}: expected all four tails to move, a complete Peahat flight or a Whisp bounce.");
        if (id == EnemyId.Peahat)
        {
            var stunTarget = entities.Entities<PeahatCharacter>().Single();
            // Wait for the real preceding-Z collision-mode update, not merely
            // a rendered grounded sprite. The source mode controls admission.
            for (int wait = 0; wait < 520 && stunTarget.CollisionMode != EnemyCollisionMode.PeahatVulnerable; wait++)
                Step(1, Vector2.Zero);
            FailIf(stunTarget.CollisionMode != EnemyCollisionMode.PeahatVulnerable,
                $"{context}: expected native vulnerable collision mode after landing.");
            int slot = Enumerable.Range(0, EnemySlotPool.Capacity).Single(i => ReferenceEquals(entities.EnemySlots.Resolve(i)?.Node, stunTarget));
            int at = first + slot * pageSize;
            var boomerang = new BoomerangItem(rooms.RuntimeState, room, stunTarget.Position,
                8, stunTarget.ZHigh, () => 0, entities.OnSoundRequested, (_, _) => { });
            try
            {
                boomerang.UpdateFrame(link.Position, link.Position, 0);
                native.CheckDeclaredItemCollision(boomerang.CollisionType, boomerang.Damage,
                    boomerang.Position, boomerang.ZHigh, (byte)(boomerang.CollisionBounds.Size.X / 2), ItemId.Boomerang);
                FailIf(native[at + 0x2e] != EnemyDamageStatusDatabase.Shared.BoomerangStun.StunCounter,
                    $"{context}: native vulnerable Peahat must admit boomerang stun.");
                var actor = entities.EnemySlots.Resolve(slot)!;
                var response = ((IBoomerangCollisionRoomEntity)actor).ApplyBoomerangCollision(boomerang, new List<RoomEntitySpawn>());
                FailIf(!response.Contact || !response.Returns || stunTarget.StunCounter != native[at + 0x2e] ||
                    unchecked((byte)stunTarget.InvincibilityCounter) != native[at + 0x2b],
                    $"{context}: Peahat actual stun admission differs.");
                // The whole countdown includes the source's final X shake.
                Step(242, Vector2.Zero);
            }
            finally { boomerang.Free(); }
        }
        if (id != EnemyId.Moldorm) return;

        // A lethal Moldorm head still uses SPEED_100 as the wall-slide
        // threshold while knockback supplies SPEED_200 as velocity.
        var sliding = entities.Entities<MoldormCharacter>().Single(actor => actor.NativeSlot != 2);
        int slideAddress = first + sliding.NativeSlot * pageSize;
        const int down = 0x10;
        var start = Enumerable.Range(16, room.Height - 32)
            .SelectMany(y => Enumerable.Range(16, room.Width - 32).Select(x => new Vector2(x + 224/256f, y + 118/256f)))
            .FirstOrDefault(p => EnemyAdjacentWallResolver.Shared.Probe(p, down, point => room.IsSolid(point)).Bitset == 4 &&
                !room.IsSolid(p) && room.GetTerrainInfo(p + new Vector2(-4, 3)).Hazard == HazardType.None &&
                room.GetTerrainInfo(p + new Vector2(4, 3)).Hazard == HazardType.None);
        FailIf(start == Vector2.Zero, $"{context}: the room must contain a one-sided south wall for lethal recoil.");
        F1Set(sliding, "_preciseHeadPosition", start);
        sliding.Position = OracleObjectMath.ToPixelPosition(start);
        native.Word(slideAddress + 12, (int)(start.X * 256));
        native.Word(slideAddress + 10, (int)(start.Y * 256));
        var origin = start - new Vector2(0, 16);
        FailIf(!sliding.TakeSwordHit(origin, sliding.Health), $"{context}: failed to apply lethal recoil.");
        sliding.ApplySwordKnockback(origin, EnemyKnockbackStrength.Normal);
        FailIf(sliding.KnockbackAngle != down || !sliding.HasActiveKnockback || !sliding.PendingKnockbackDeath,
            $"{context}: expected a pending lethal south recoil.");
        // stage the post-collision bytes on the native engine, then execute
        // enemyCode4f and updateEnemies rather than reimplementing recoil.
        native[slideAddress + 0x29] = 0;
        native[slideAddress + 0x24] &= 0x7f;
        native[slideAddress + 0x2a] |= 0x80;
        native[slideAddress + 0x2b] = (byte)sliding.InvincibilityCounter;
        native[slideAddress + 0x2c] = down;
        native[slideAddress + 0x2d] = (byte)sliding.KnockbackCounter;
        int slideSlot = sliding.NativeSlot, visit = 0;
        while (native[slideAddress] != 0 && visit < 40)
        {
            app.Step(1, Vector2.Zero, batched: batched, afterUpdate: () =>
            {
                visit++;
                native.AdvanceEnemies(entities.FrameCounter);
                native.AdvanceParts();
                bool occupied = native[slideAddress] != 0;
                FailIf((entities.EnemySlots.Resolve(slideSlot) != null) != occupied,
                    $"{context}: lethal wall recoil retired slot {slideSlot} on the wrong visit {visit}.");
                if (!occupied) return;
                Vector2 expected = new(native.Word(slideAddress + 12) / 256f, native.Word(slideAddress + 10) / 256f);
                FailIf(sliding.NativeLogicalPosition != expected || sliding.KnockbackCounter != native[slideAddress + 0x2d],
                    $"{context}: wall recoil visit {visit}, XY {sliding.NativeLogicalPosition}/{expected}, counter {sliding.KnockbackCounter}/{native[slideAddress + 0x2d]}.");
                if (visit == 2)
                    FailIf(expected != start - new Vector2(96/256f, 0) || sliding.KnockbackCounter == 0,
                        $"{context}: one-sided wall must slide the head left by $60 and retain recoil.");
            });
        }
        FailIf(native[slideAddress] != 0, $"{context}: lethal wall recoil did not reach native death.");

        // neither dungeon head may publish the Seasons overworld jewel signal.
        // stage the zero-health dispatch after recoil, with unrelated scratch bits live.
        const int scratch = 0xcfc0, marker = 0x82;
        var victim = entities.Entities<MoldormCharacter>().Single(actor => actor.NativeSlot == 2);
        int target = first + 2 * pageSize;
        FailIf(!victim.TakeDeferredNoKnockbackHit(link.Position, 8), $"{context}: could not stage head death.");
        native[target + 0x29] = 0;
        native[target + 0x24] &= 0x7f;
        rooms.RuntimeState.SetWramByte(scratch, marker);
        native[scratch] = marker;
        app.Step(2, Vector2.Zero, batched: batched, afterUpdate: () =>
        {
            native.AdvanceEnemies(entities.FrameCounter);
            native.AdvanceParts();
            FailIf(entities.EnemySlots.Resolve(2) != null || native[target] != 0 ||
                native[scratch] != marker || rooms.RuntimeState.ReadWramByte(scratch) != native[scratch],
                $"{context}: dungeon head death changed $cfc0 or failed to retire slot 2.");
        });
    }
}

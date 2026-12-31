namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedPiranhaBiteRom()
    {
        foreach (var game in new[] { OracleGame.Seasons, OracleGame.Ages })
        // press on the last reachable rising update, one update too late,
        // just before the descent reaches the mouth, or while submerged.
        foreach (int delay in new[] { 5, 6, 43, -1 })
            WithGameplayCheckpoint(game, (root, batched) => CheckPiranhaBite(root, batched, delay));
    }

    private static Vector2 StagePiranhaPool(FrontendValidationRoot root, int count)
    {
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var entities = session.Entities;
        bool ages = rooms.SaveData.Game == OracleGame.Ages;
        if (ages) root.LoadDebugRoom(0, 0x43);
        else root._seasonsGameplay!.LoadRoom(0x3e, season: 0);
        var room = rooms.CurrentRoom;
        // isolate the leap from horizontal swimming in a single pool. Ages
        // has no $1e placement, so use the same fixed enemy fixture there.
        for (int y = 56; y <= 88; y += 16)
        for (int x = 40; x <= 120; x += 16)
            room.SetPositionTileAndCollision(new(x, y), (byte)(ages ? 0x3a : 0x04), 0, 0);
        Vector2 fishPosition = new(88.5f, 70);
        room.SetPositionTileAndCollision(fishPosition, 0xfd, 0, 0);
        if (ages)
        {
            entities.Clear();
            var factory = new CommonRoomEntityFactory(entities);
            for (int i = 0; i < count; i++)
                entities.AddEntity(factory.CreateNativeEnemy(new(rooms.AssetRoot, EnemyId.Piranha, 0, 0x84, 0,
                    i + 1, "Ages $1e:$00 pool fixture"), room, fishPosition, $"PiranhaFixture{i}"));
        }
        else
        {
            foreach (var actor in entities.EntityAdapters<IRoomEntity>().ToArray())
                if (actor.Node is not PiranhaCharacter || entities.EnemySlots.IndexOf(actor) >= count)
                    entities.RetireEntity(actor);
        }
        return fishPosition;
    }

    [Godot.IgnoreMember]
    private void ValidateSharedPiranhaSeedRom()
    {
        foreach (var game in new[] { OracleGame.Seasons, OracleGame.Ages })
        foreach (byte roll in new byte[] { 0, 2 })
            WithGameplayCheckpoint(game, (root, batched) => CheckPiranhaSeed(root, batched, roll));
    }

    private static void CheckPiranhaSeed(FrontendValidationRoot root, bool batched, byte roll)
    {
        const int enemy = 0xd080;
        Vector2 point = StagePiranhaPool(root, 1);
        var session = root._gameplaySession!;
        var entities = session.Entities;
        var fish = entities.Entities<PiranhaCharacter>().Single();
        fish.Position = point;
        var link = root._scene.Player;
        link.WarpTo(new(72, 70));
        link.Face(Vector2I.Right);
        EnsureSeedSatchel(link.Inventory);
        link.Inventory.GiveTreasure(TreasureId.MysterySeeds, 8);
        link.Inventory.SelectSatchelSeeds(TreasureId.MysterySeeds - TreasureId.EmberSeeds);
        link.Inventory.EquipA(TreasureId.SeedSatchel);
        link.Inventory.EquipB(0);
        var rom = SharedNativeEnemyReference(session.Rooms, link, EnemyId.Piranha);
        rom[0xcbca] = 0;
        rom[0xd008] = ObjectDirection.Right;
        rom[0xd009] = ObjectAngle.Right;
        rom.InitializeWalkingAnimation();
        rom[0xcd00] = rom[0xcdd1] = 1;
        rom[enemy] = 1;
        rom[enemy + 1] = EnemyId.Piranha;
        rom.Word(enemy + 10, (int)(point.Y * 256));
        rom.Word(enemy + 12, (int)(point.X * 256));
        var app = new ApplicationValidationFixture(root);
        app.Step(1, Vector2.Zero);
        rom.AdvanceEnemies(entities.FrameCounter);
        // force the two Mystery Seed outcomes at throw time. Reserve the PART
        // pool so a flame cannot replace the imported Ember stun with its own.
        if (roll == 0)
            for (int slot = 0; slot < 16; slot++)
            {
                entities.AddEntity(new NativeCategoryProbe(NativeObjectPool.Part));
                rom[0xd0c0 + slot * 0x100] = 1;
            }
        fish.Counter = rom[enemy + 6] = 1;
        entities.Random.RestoreState(entities.Random.CaptureState() with { Rng1 = roll, Rng2 = 0 });
        rom[0xff94] = roll;
        rom[0xff95] = 0;
        rom.ClearSounds();
        var sounds = root._sound.AttachPlayRequestAudit();
        string context = $"{session.Rooms.SaveData.Game} $1e:$00 Mystery Seed roll {roll}, batch={batched}";
        int tick = 0, contact = 0;
        void Compare()
        {
            rom.UpdateLinkItems(entities.FrameCounter, ++tick == 1 ? 1 : 0, interactions: true,
                beforeInteractions: () => rom.AdvanceEnemies(entities.FrameCounter));
            rom.CheckEnemyAndPartCollisions();
            bool stunned = rom[enemy + 0x2e] != 0;
            if (stunned && contact == 0) contact = tick;
            var fields = TasObjectSlots.Capture(session, link, true).Slots["enemy"][0].fields;
            FailIf(fields["stun_counter"] is not int stun || stun != rom[enemy + 0x2e],
                $"{context} update {tick}: strict TAS stun countdown differs.");
            FailIf(fish.Health != rom[enemy + 0x29] || fish.NativeHitPending != ((rom[enemy + 0x2a] & 0x80) != 0) ||
                fish.InvincibilityCounter != (sbyte)rom[enemy + 0x2b] || fish.Stunned != stunned ||
                !sounds.Requests.SequenceEqual(rom.Sounds),
                $"{context} update {tick}: HP {fish.Health}/{rom[enemy + 0x29]}, hit {fish.NativeHitPending}/${rom[enemy + 0x2a]:x2}, " +
                $"invincibility {fish.InvincibilityCounter}/{(sbyte)rom[enemy + 0x2b]}, stun {fish.Stunned}/{rom[enemy + 0x2e]}, " +
                $"sounds [{string.Join(',', sounds.Requests)}]/[{string.Join(',', rom.Sounds)}].");
        }
        app.Step(1, Vector2.Zero, ["attack"], ["attack"], batched, Compare);
        app.Step(16, Vector2.Zero, batched: batched, afterUpdate: Compare);
        FailIf(contact == 0 || (fish.Health < 3) != (roll == 0), $"{context}: expected the selected seed to hit a leaping fish.");
        app.Step(roll == 0 ? 180 : 480, Vector2.Zero, batched: batched, afterUpdate: Compare);
        FailIf(fish.Stunned || fish.InvincibilityCounter != 0, $"{context}: expected recovery after contact on {contact}.");
    }

    private static void CheckPiranhaBite(FrontendValidationRoot root, bool batched, int delay)
    {
        const int first = 0xd080, stride = 0x100, direction = ObjectDirection.Right;
        bool edge = delay == 5;
        int count = edge ? 3 : 1;
        Vector2 fishPosition = StagePiranhaPool(root, count);
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var entities = session.Entities;
        var link = root._scene.Player;
        var room = rooms.CurrentRoom;
        // the right-facing mouth is at X+10. At the edge two fish are
        // exactly 14 high-byte pixels away and the third is one pixel beyond.
        Vector2 origin = new(edge ? 64 : delay < 0 ? 76 : 68, 72);
        link.WarpTo(origin);
        rooms.SaveData.WriteField("wDimitriState", 0x80);
        entities.Spawn(new DimitriCompanionSpawn(origin, direction, 0, room.Id, Riding: true));
        CompanionRuntimeState.BeginAnimalRide(rooms.RuntimeState, rooms.SaveData, SpecialObjectId.Dimitri, origin, direction);
        var rom = MountedEnemyReference(rooms, entities, link, EnemyId.Piranha, SpecialObjectId.Dimitri, origin, direction);
        rom[0xcd00] = 1;
        rom[0xcdd1] = (byte)count;
        var fish = entities.Entities<PiranhaCharacter>();
        for (int i = 0; i < count; i++)
        {
            int at = first + i * stride;
            Vector2 point = i == 2 ? fishPosition + Vector2.Right : fishPosition;
            fish[i].Position = point;
            rom[at] = 1;
            rom[at + 1] = EnemyId.Piranha;
            rom.Word(at + 12, (int)(point.X * 256));
            rom.Word(at + 10, (int)(point.Y * 256));
        }
        var app = new ApplicationValidationFixture(root);
        var sounds = root._sound.AttachPlayRequestAudit();
        int tick = 0, keys = 0;
        var swallowed = new HashSet<int>();
        string context = $"{rooms.SaveData.Game} $1e:$00 bite delay {delay}, batch={batched}";
        app.Step(1, Vector2.Zero, batched: batched, afterUpdate: Compare);
        for (int i = 0; i < count; i++)
            fish[i].Counter = rom[first + i * stride + 6] = (byte)(delay < 0 ? 100 : 1);
        if (delay > 0) app.Step(delay, Vector2.Zero, batched: batched, afterUpdate: Compare);
        keys = 1;
        app.Step(1, Vector2.Zero, ["attack"], ["attack"], batched, Compare);
        keys = 0;
        if (edge)
        {
            // let the mouth consume its signal while enemy dispatch is frozen.
            rooms.RuntimeState.SetField("wDisabledObjects", rom[0xcc8a] = 4);
            app.Step(2, Vector2.Zero, batched: batched, afterUpdate: Compare);
            rooms.RuntimeState.SetField("wDisabledObjects", rom[0xcc8a] = 0);
        }
        app.Step(60, Vector2.Zero, batched: batched, afterUpdate: Compare);
        FailIf(swallowed.Count != (edge ? 2 : delay == 43 ? 1 : 0) || rom[0xd104] != AnimalCompanionState.Riding,
            $"{context}: unexpected native bite count {swallowed.Count} or control did not return.");

        void Compare()
        {
            int frame = entities.FrameCounter;
            rom.UpdateLinkItems(frame, keys, interactions: true, beforeInteractions: () => rom.AdvanceEnemies(frame));
            rom.CheckEnemyAndPartCollisions();
            string where = $"{context}, update {++tick}";
            for (int i = 0; i < count; i++)
            {
                int at = first + i * stride;
                bool active = rom[at] != 0;
                var actor = entities.EnemySlots.At(i)?.PresentationNode as PiranhaCharacter;
                bool pending = active && (rom[at + 0x3f] & 0x80) != 0;
                FailIf(entities.EnemySlots.IsReserved(i) != active || active != (actor != null) ||
                    active && (actor!.Health != rom[at + 0x29] || actor.SwallowPending != pending ||
                    actor.CollisionEnabled != ((rom[at + 0x24] & 0x80) != 0) || actor.ZHigh != (sbyte)rom[at + 15]),
                    $"{where} slot {i}: HP {actor?.Health}/{rom[at + 0x29]}, active {actor != null}/{active}, Z {actor?.ZHigh}/{(sbyte)rom[at + 15]}.");
                if (pending) swallowed.Add(i);
            }
            int mouths = Enumerable.Range(0xd6, 10).Count(p => rom[p << 8] != 0 && rom[(p << 8) + 1] == 0x2b);
            FailIf(entities.Entities<DimitriMouthRoomEntity>().Count != mouths || entities.RoomEnemyCount != rom[0xcdd1] ||
                entities.Entities<EnemyDeathPuffEffect>().Count != 0,
                $"{where}: mouth lifetime, defeat or room count differs ({entities.RoomEnemyCount}/{rom[0xcdd1]}).");
            FailIf(!sounds.Requests.SequenceEqual(rom.Sounds),
                $"{where}: cues [{string.Join(',', sounds.Requests)}]/[{string.Join(',', rom.Sounds)}].");
            foreach (int at in new[] { 0xd104, 0xd105, 0xd106, 0xd135, CompanionRuntimeState.ContactSignal })
                FailIf(rooms.RuntimeState.ReadWramByte(at) != rom[at],
                    $"{where}: ${at:x4} {rooms.RuntimeState.ReadWramByte(at)}/{rom[at]}.");
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSharedPiranhaRom()
    {
        foreach (var game in new[] { OracleGame.Seasons, OracleGame.Ages })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                if (game == OracleGame.Ages) CheckPiranhas(root, game, batched, 0);
                else foreach (byte season in new byte[] { 0, 1, 2, 3, 0 })
                    CheckPiranhas(root, game, batched, season);
            });
    }

    private static void CheckPiranhas(FrontendValidationRoot root, OracleGame game, bool batched, byte season)
    {
        const int id = 0x1e, destination = 0x3e, first = 0xd080, stride = 0x100;
        bool ages = game == OracleGame.Ages;
        int count = ages ? 1 : season == 3 ? 0 : 3;
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var entities = session.Entities;
        var link = root._scene.Player;
        var app = new ApplicationValidationFixture(root);
        if (ages)
        {
            // Ages has enemyCode1e but no placement. Give both allocators a fixed
            // $1e:$00 fixture on a strip of $f9, the first Ages swim tile.
            root.LoadDebugRoom(0, 0x43);
            entities.Clear();
            for (int x = 24; x <= 136; x += 16)
                rooms.CurrentRoom.SetPositionTileAndCollision(new(x, 56), 0xf9, 0, 0);
        }
        else root._seasonsGameplay!.LoadRoom(destination, season, spawn: false);
        var room = rooms.CurrentRoom;
        string context = $"{game} $0:${room.Id:x2} ENEMY $1e:$00 season {season}, batch={batched}";
        var seed = entities.Random.CaptureState() with { Rng1 = 0x1c, Rng2 = 0x13 };
        entities.Random.RestoreState(seed);
        var rom = SharedNativeEnemyReference(rooms, link, id);
        rom[0xff94] = seed.Rng1;
        rom[0xff95] = seed.Rng2;
        if (ages)
        {
            const byte x = 56, y = 56;
            var handler = new EnemyHandlerDescriptor(rooms.AssetRoot, id, 0, 0x84,
                EnemyHandlerClassification.OrderedImplemented, EnemyHandlerKind.Piranha, "ENEMY_PIRANHA", context);
            var source = new RoomObjectRecord(0, room.Id, 0, RoomObjectKind.FixedEnemy, id, 0, 0, 1, y, x,
                room.GetPackedPosition(new(x, y)), 0xff) { SourceOverride = context };
            var factory = new CommonRoomEntityFactory(entities);
            var placement = EnemyPlacementContext.Unrestricted;
            EnemyPlacementReservations.BeginRoomParse(rooms.RuntimeState);
            var binding = new NativePlacementBinding(0, (point, index) =>
                [factory.TryCreateEnemy(handler, source, room, point, 0, index, placement)!]);
            foreach (var actor in entities.PlaceRoomObject(source, room, placement, binding: binding))
                entities.AddEntity(actor);
            rom.ParseObjectStream([0xf7, 0, id, 0, y, x, 0xff]);
        }
        else
        {
            entities.LoadRoom(0, room, EnemyPlacementContext.FromWarpDestination(0xf0));
            rom[0xcc32] = season;
            rom[0xcc4a] = 0xf0;
            rom.GeneratePlacementBuffer();
            rom.ParseObjectAddress(NativeObjectStreamDatabase.For(rooms.AssetRoot).Root(0, destination));
        }
        FailIf(entities.Entities<PiranhaCharacter>().Count != count || entities.EnemySlots.ReservedCount != count ||
            entities.RoomEnemyCount != count || rom[0xcdd1] != count,
            $"{context}: expected {count} fish, got {entities.Entities<PiranhaCharacter>().Count}, room counts {entities.RoomEnemyCount}/{rom[0xcdd1]}.");
        if (count == 0) return;
        for (int slot = 0; slot < count; slot++)
        {
            var actor = (PiranhaCharacter)entities.EnemySlots.At(slot)!.PresentationNode!;
            int address = first + stride * slot;
            FailIf(!actor.InitializationPending || actor.Health != rom[address + 0x29] || rom[address + 0x29] != 0,
                $"{context}: fish {slot} must retain native state-zero health {rom[address + 0x29]} until its first update.");
        }

        rom[0xcd00] = 1;
        link.BeginCutsceneControl();
        entities.DisableLinkCollisionsAndMenu();
        var graphics = new LinkCollisionRom(game: game);
        graphics.Call(ages ? 0x050b : 0x04e7, bank: 0, accumulator: 0x0f);
        graphics.Call(ages ? 0x0672 : 0x064e, speed: 31, angle: ages ? 0x6b : 0x6a,
            bank: 0, objectPage: 0x80, objectOffset: 0, dataAddress: ages ? 0x6bf6 : 0x5056, restoresBank: false);
        var poses = new HashSet<int>();
        var sounds = new List<int>();
        int tick = 0, start = rooms.SaveData.ReadField("wPlaytimeCounter");
        var landed = new bool[count];
        bool playerInput = false, smelled = false, released = false, sword = false;
        int keys = 0;
        entities.SoundRequested += sounds.Add;
        try
        {
            rooms.RuntimeState.SetField("wDisabledObjects", rom[0xcc8a] = 6);
            app.Step(3, Vector2.Zero, batched: batched, afterUpdate: Compare);
            rooms.RuntimeState.SetField("wDisabledObjects", rom[0xcc8a] = 0);
            if (ages || season == 2)
            {
                int firstLeap = Enumerable.Range(0, count).Min(i => rom[first + i * stride + 6]);
                app.Step(firstLeap - 1, Vector2.Zero, batched: batched, afterUpdate: Compare);
                FillClinkSlots(entities, address => rom[address], (address, value) => rom[address] = value, lifetime: 1);
                app.Step(2, Vector2.Zero, batched: batched, afterUpdate: Compare);
                FailIf(!entities.InteractionSlotAvailable || entities.Entities<SplashEffect>().Count != 0,
                    $"{context}: full interaction pool must skip the launch splash without retrying.");
            }
            app.Step(330, Vector2.Zero, batched: batched, afterUpdate: Compare);
            if (ages || season == 1)
            {
                // stage a dry throw lane below the fish, then use the real satchel.
                for (int x = 40; x <= 120; x += 16)
                    room.SetPositionTileAndCollision(new(x, 104), (byte)(ages ? 0x3a : 0x04), 0, 0);
                link.EndCutsceneControl();
                entities.EnableLinkCollisionsAndMenu();
                link.WarpTo(new(56, 104));
                link.Face(Vector2I.Right);
                EnsureSeedSatchel(link.Inventory);
                link.Inventory.GiveTreasure(TreasureId.ScentSeeds, 8);
                link.Inventory.SelectSatchelSeeds(1);
                link.Inventory.EquipA(TreasureId.SeedSatchel);
                link.Inventory.EquipB(0);
                rom.LoadSave(rooms.SaveData);
                rom.CopyRoom(room);
                rom.Word(0xd00c, 56 << 8);
                rom.Word(0xd00a, 104 << 8);
                rom[0xd008] = 1;
                rom[0xd009] = 8;
                rom.InitializeWalkingAnimation();
                playerInput = true;
                keys = 1;
                app.Step(1, Vector2.Zero, ["attack"], ["attack"], batched, Compare);
                keys = 0;
                app.Step(380, Vector2.Zero, batched: batched, afterUpdate: Compare);
                FailIf(!released, $"{context}: Scent Seed did not activate and expire.");
                CheckSword();
            }
        }
        finally
        {
            entities.SoundRequested -= sounds.Add;
            if (!playerInput)
            {
                entities.EnableLinkCollisionsAndMenu();
                link.EndCutsceneControl();
            }
        }
        FailIf(landed.Contains(false) || poses.Count < 4 || !poses.Contains(0) || !poses.Contains(1),
            $"{context}: expected reversals and a completed leap per slot, saw poses {string.Join(',', poses)}.");

        void CheckSword()
        {
            // isolate a one-tile pool within sword reach. Start the second swing
            // just before takeoff so the same blade meets both collision modes.
            for (int wait = 0; wait < 52 && rom[first + 4] != 8; wait++)
                app.Step(1, Vector2.Zero, afterUpdate: Compare);
            FailIf(rom[first + 4] != 8, $"{context}: expected a submerged target.");
            var fish = (PiranhaCharacter)entities.EnemySlots.At(0)!.PresentationNode!;
            room.SetPositionTileAndCollision(new(72, 104), 0xfd, 0, 0);
            rom.CopyRoom(room);
            fish.Position = new(72, 104);
            rom.Word(first + 12, 72 << 8);
            rom.Word(first + 10, 104 << 8);
            link.Inventory.GiveTreasure(TreasureId.Sword, 1);
            link.Inventory.EquipA(TreasureId.Sword);
            rom.LoadSave(rooms.SaveData);
            sword = true;
            foreach (byte delay in new byte[] { 64, 3 })
            {
                fish.Counter = rom[first + 6] = delay;
                keys = 1;
                app.Step(1, Vector2.Zero, ["attack"], ["attack"], batched, Compare);
                keys = 0;
                app.Step(28, Vector2.Zero, batched: batched, afterUpdate: Compare);
                FailIf(link.IsAttacking || (fish.Health < 3) != (delay == 3),
                    $"{context}: sword with leap delay {delay}, health {fish.Health}, attacking {link.IsAttacking}.");
            }
            app.Step(48, Vector2.Zero, batched: batched, afterUpdate: Compare);
        }

        void Compare()
        {
            int frame = (start + ++tick) & 0xff;
            string at = $"{context} update {tick}";
            for (int slot = 0; slot < count; slot++)
                landed[slot] |= rom[first + stride * slot + 4] == 9 &&
                    ((PiranhaCharacter)entities.EnemySlots.At(slot)!.PresentationNode!).State == PiranhaState.Swimming;
            if (playerInput)
            {
                rom.UpdateLinkItems(frame, keys, interactions: true, beforeInteractions: () => rom.AdvanceEnemies(frame));
                if (sword) rom.CheckEnemyAndPartCollisions();
                bool active = rom.ReadNativeByte(ages ? 0xccd9 : 0xccf0) != 0;
                FailIf(active != entities.ActiveScentSeedTarget().HasValue, $"{at}: Scent Seed publication differs.");
                released |= smelled && !active;
                smelled |= active;
            }
            else
            {
                rom.AdvanceEnemies(frame);
                rom.AdvanceInteractions(frame);
            }
            var rng = entities.Random.CaptureState();
            FailIf(rng.Calls - seed.Calls != rom.RandomCalls || rng.Rng1 != rom[0xff94] || rng.Rng2 != rom[0xff95],
                $"{at}: RNG draws {rng.Calls - seed.Calls}/{rom.RandomCalls}.");
            for (int slot = 0; slot < count; slot++)
            {
                int address = first + stride * slot;
                var actor = (PiranhaCharacter)entities.EnemySlots.At(slot)!.PresentationNode!;
                var position = new Vector2(rom.Word(address + 12), rom.Word(address + 10)) / 256;
                int z = (short)rom.Word(address + 14), speedZ = (short)rom.Word(address + 20);
                int mode = ((PiranhaRoomEntity)entities.EnemySlots.Resolve(slot)!).DimitriCollisionMode;
                FailIf(actor.NativeHitPending != ((rom[address + 0x2a] & 0x80) != 0) ||
                    actor.InvincibilityCounter != (sbyte)rom[address + 0x2b] || actor.KnockbackCounter != rom[address + 0x2d],
                    $"{at} slot {slot}: hit {actor.NativeHitPending}/${rom[address+0x2a]:x2}, invincibility {actor.InvincibilityCounter}/{rom[address+0x2b]}, recoil {actor.KnockbackCounter}/{rom[address+0x2d]}.");
                FailIf(rom[address + 1] != id || rom[address + 2] != 0 || (int)actor.State != rom[address + 4] ||
                    actor.Counter != rom[address + 6] || actor.Angle != rom[address + 9] || actor.Position != position ||
                    actor.ZFixed != z || actor.SpeedZ != speedZ || actor.Speed != rom[address + 16] ||
                    actor.Health != rom[address + 0x29] || mode != (rom[address + 0x25] & 0x7f),
                    $"{at} slot {slot}: {actor.State}/{rom[address+4]}, timer {actor.Counter}/{rom[address+6]}, " +
                    $"XY {actor.Position}/{position}, Z {actor.ZFixed}/{z}, speedZ {actor.SpeedZ}/{speedZ}, mode ${mode:x2}/${rom[address+0x25]:x2}.");
                int pose = rom[address + 0x30];
                FailIf(!actor.Visible || actor.AnimationIndex != pose ||
                    actor.ZIndex != ObjectDrawPriority.FromVisible(rom[address + 0x1a]) ||
                    actor.TerrainShadowDrawn != (z < 0 && rom.QueuesTerrainShadow(address)),
                    $"{at} slot {slot}: pose {actor.AnimationIndex}/{pose}, priority {actor.ZIndex}/${rom[address+0x1a]:x2}, shadow {actor.TerrainShadowDrawn}, frame {entities.FrameCounter}/{frame}, Z {z}.");
                if (poses.Add(pose))
                    CompareObjectPixels(game, rom, graphics, actor.CurrentDrawTexture, actor.Animation.CurrentOffset, address, at, 4);
            }
            var effects = entities.Entities<SplashEffect>().OrderBy(effect => entities.InteractionSlot(effect)).ToArray();
            int index = 0;
            for (int address = 0xd240; address <= 0xdf40; address += stride)
            {
                if (rom[address] == 0 || rom[address + 1] != 3) continue;
                FailIf(index >= effects.Length, $"{at}: missing splash in ${address:x4}.");
                var effect = effects[index++];
                FailIf(entities.InteractionSlot(effect) != (address >> 8) - 0xd0 || effect.IsLava ||
                    effect.Position != new Vector2(rom[address + 13], rom[address + 11]) || effect.ZHigh != rom[address + 15] ||
                    effect.Initialized != (rom[address + 4] != 0) ||
                    effect.Initialized && effect.AnimationCounter != rom[address + 0x20],
                    $"{at}: splash ${address:x4} position, visibility or counter differs.");
            }
            FailIf(index != effects.Length || sounds.Count(cue => cue == SoundId.SndSplash) != rom.Sounds.Count(cue => cue == 0x87) ||
                sounds.Count(cue => cue == SoundId.SndDamageEnemy) != rom.Sounds.Count(cue => cue == SoundId.SndDamageEnemy),
                $"{at}: splashes {effects.Length}/{index}, sounds [{string.Join(',',sounds)}]/[{string.Join(',',rom.Sounds)}].");
        }
    }
}

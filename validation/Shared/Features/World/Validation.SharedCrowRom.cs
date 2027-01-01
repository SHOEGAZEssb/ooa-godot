namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedCrowRom()
    {
        foreach (var game in new[] { OracleGame.Seasons, OracleGame.Ages })
            WithGameplayCheckpoint(game, (root, batched) => CheckCrowRooms(root, game, batched));
    }

    [Godot.IgnoreMember]
    private void ValidateSharedCrowEmberRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                foreach (int id in new[] { EnemyId.Crow, EnemyId.BlueCrow })
                    CheckCrowEmber(root, batched, id);
            });
    }

    private static void CheckCrowEmber(FrontendValidationRoot root, bool batched, int id)
    {
        const int at = 0xd080, part = 0xd0c0;
        var session = root._gameplaySession!;
        var game = session.Rooms.RuntimeState.Game;
        var entities = session.Entities;
        var link = root._scene.Player;
        var room = session.Rooms.CurrentRoom;
        string context = $"{game} Crow ${id:x2}:$00 burning";
        entities.Clear();
        link.WarpTo(new(88, 72));
        link.BeginCutsceneControl();
        entities.DisableLinkCollisionsAndMenu();
        var random = entities.Random.CaptureState();
        var native = SharedNativeEnemyReference(session.Rooms, link, id);
        native[0xff94] = random.Rng1;
        native[0xff95] = random.Rng2;
        native.ParseObjectStream([0xf7, 0, (byte)id, 0, 40, 72, 0xff]);
        native[0xcd00] = 1;
        var row = new RoomObjectRecord(0, room.Id, 0, RoomObjectKind.FixedEnemy,
            id, 0, 0, 1, 40, 72, room.GetPackedPosition(new(72, 40)), 0xff)
            { SourceOverride = context };
        EnemyPlacementReservations.BeginRoomParse(session.Rooms.RuntimeState);
        AddCrowFixtureActor(root, row, 0);
        var crow = entities.Entities<CrowCharacter>().Single();
        var adapter = entities.EntityAdapters<CrowRoomEntity>().Single();
        var app = new ApplicationValidationFixture(root);
        app.Step(28, Vector2.Zero, batched: batched,
            afterUpdate: () => native.AdvanceEnemies(entities.FrameCounter));
        FailIf(crow.SourceState != 10 || native[at + 4] != 10 || !crow.CollisionEnabled,
            $"{context}: the real Crow must launch before the collision.");
        FailIf(!SeedSatchelDatabase.For(session.Rooms.AssetRoot).TryGet(ItemId.EmberSeed, out var ember),
            $"{context}: missing source Ember Seed.");
        int collision = ember.Collision & ObjectCollisionFlags.TypeMask;
        int damage = -unchecked((sbyte)ember.Damage);
        var radius = new Vector2(ember.CollisionRadiusX, ember.CollisionRadiusY);
        native[0xcbca] = 0;
        native.CheckDeclaredItemCollision(collision, damage, crow.Position, 0,
            (byte)ember.CollisionRadiusX, itemId: ItemId.EmberSeed);
        var spawns = new List<RoomEntitySpawn>();
        var response = adapter.ApplySeedCollision(new Rect2(crow.Position - radius, radius * 2),
            crow.Position, ember, collision, spawns);
        FailIf(!response.Contact || response.Effect != SeedHitResult.Activate ||
            response.DisableCollision != true || spawns.SingleOrDefault() is not BurningEnemySpawn ||
            native[part] == 0 || native[part + 1] != 0x12,
            $"{context}: the shared collision must allocate PART$12 and consume the seed's collision.");
        foreach (var spawn in spawns) FailIf(!entities.TryCreatePart(spawn), $"{context}: expected free flame part slot.");

        void Compare(int visit)
        {
            bool nativeAlive = native[at] != 0;
            bool cloneAlive = entities.EnemySlots.Resolve(0) is CrowRoomEntity;
            FailIf(nativeAlive != cloneAlive, $"{context} visit {visit}: Crow slot lifetime differs.");
            bool nativeFlame = native[part] != 0 && native[part + 1] == 0x12;
            FailIf(nativeFlame != entities.Entities<BurningEnemyPart>().Any(),
                $"{context} visit {visit}: flame slot lifetime differs.");
            // The death puff uses the ground Y plus its separate signed Z,
            // not the already-projected Crow sprite coordinates.
            for (int slot = 0; slot < 16; slot++)
            {
                int address = 0xd0c0 + slot * 0x100;
                bool nativePuff = native[address] != 0 && native[address + 1] == PartId.EnemyDestroyed;
                var clonePuff = entities.PartSlots.Resolve(slot)?.Node as EnemyDeathPuffEffect;
                FailIf(nativePuff != (clonePuff is not null), $"{context}: death puff slot {slot} differs.");
                if (clonePuff is not null)
                    FailIf(clonePuff.Position != new Vector2(native.Word(address + 12), native.Word(address + 10)) / 256 ||
                        clonePuff.ZHigh != unchecked((sbyte)native[address + 15]),
                        $"{context}: death puff must retain native ground XY and separate ZH.");
            }
            if (!nativeAlive) return;
            FailIf(crow.Health != native[at + 0x29] ||
                crow.NativeHitPending != ((native[at + 0x2a] & 0x80) != 0) ||
                unchecked((byte)crow.InvincibilityCounter) != native[at + 0x2b] ||
                crow.StunCounter != native[at + 0x2e] ||
                crow.CollisionEnabled != ((native[at + 0x24] & 0x80) != 0) ||
                crow.ZFixed != unchecked((short)native.Word(at + 14)) ||
                crow.PrecisePosition != new Vector2(native.Word(at + 12), native.Word(at + 10)) / 256,
                $"{context} visit {visit}: HP {crow.Health}/{native[at + 0x29]}, invincibility {(byte)crow.InvincibilityCounter}/{native[at + 0x2b]}, stun {crow.StunCounter}/{native[at + 0x2e]}, Z {crow.ZFixed}/{unchecked((short)native.Word(at + 14))}.");
        }
        Compare(0);
        int remainingHealth = native[at + 0x29];
        int tick = 0;
        native[0xcbca] = 1;
        app.Step(61, Vector2.Zero, batched: batched, afterUpdate: () =>
        {
            native.AdvanceEnemies(entities.FrameCounter);
            native.AdvanceParts();
            Compare(++tick);
        });
        bool shouldSurvive = remainingHealth != 0;
        FailIf((native[at] != 0) != shouldSurvive ||
            (entities.EnemySlots.Resolve(0) is CrowRoomEntity) != shouldSurvive,
            $"{context}: native Ember damage must restore remaining HP or retire a lethal burn.");
        entities.EnableLinkCollisionsAndMenu();
        link.EndCutsceneControl();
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
                    FailIf(crow.Health != rom[at + 0x29], $"{where} native Crow health initialization differs.");
                    if (tick == 0) continue;
                    if (tick == 1)
                    {
                        var captured = TasObjectSlots.CaptureSlot(session, link, true, "enemy", slot);
                        FailIf(captured.fields["collision_mode"] is not int mode || mode != rom[at + 0x25],
                            $"{where}: TAS collision mode differs.");
                    }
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
        if (!ages) CheckPerchedCrowFixture(root, graphics, batched, EnemyId.Crow);
        CheckPerchedCrowFixture(root, graphics, batched, EnemyId.BlueCrow);
        CheckBlueCrowFlockFixture(root, batched);
    }

    private static void CheckBlueCrowFlockFixture(FrontendValidationRoot root, bool batched)
    {
        // The shared handler scans only ID $41 when counting active crows.
        // A three-Blue-Crow fixture deliberately exercises that native oversight.
        var session = root._gameplaySession!;
        var entities = session.Entities;
        var link = root._scene.Player;
        var room = session.Rooms.CurrentRoom;
        var game = session.Rooms.RuntimeState.Game;
        entities.Clear();
        link.WarpTo(new(72, 64));
        link.BeginCutsceneControl();
        entities.DisableLinkCollisionsAndMenu();
        var seed = entities.Random.CaptureState();
        var rom = SharedNativeEnemyReference(session.Rooms, link, EnemyId.BlueCrow);
        rom[0xff94] = seed.Rng1;
        rom[0xff95] = seed.Rng2;
        rom.ParseObjectStream([0xf7, 0, EnemyId.BlueCrow, 1, 0, 0,
            0xf7, 0, EnemyId.BlueCrow, 1, 0, 0,
            0xf7, 0, EnemyId.BlueCrow, 1, 0, 0, 0xff]);
        rom[0xcd00] = 1;
        EnemyPlacementReservations.BeginRoomParse(session.Rooms.RuntimeState);
        for (int i = 0; i < 3; i++)
        {
            var row = new RoomObjectRecord(0, room.Id, i, RoomObjectKind.FixedEnemy,
                EnemyId.BlueCrow, 1, 0, 1, 0, 0, 0, 0xff) { SourceOverride = "Blue Crow native flock fixture" };
            AddCrowFixtureActor(root, row, i);
        }

        int tick = 0, startFrame = entities.FrameCounter;
        new ApplicationValidationFixture(root).Step(72, Vector2.Zero, batched: batched, afterUpdate: () =>
        {
            rom.AdvanceEnemies(startFrame + ++tick);
            for (int i = 0; i < 3; i++)
            {
                int at = 0xd080 + i * 0x100;
                var crow = (entities.EnemySlots.Resolve(i) as CrowRoomEntity)?.Node as CrowCharacter
                    ?? throw new InvalidOperationException($"{game} Blue Crow {i} missing.");
                FailIf(crow.SourceState != rom[at + 4] || crow.Counter1 != rom[at + 6] ||
                    crow.PrecisePosition != new Vector2(rom.Word(at + 12), rom.Word(at + 10)) / 256 ||
                    crow.Health != rom[at + 0x29] || crow.Visible != ((rom[at + 0x1a] & 0x80) != 0),
                    $"{game} Blue Crow {i} update {tick}: native flock admission/motion differs.");
            }
            var rng = entities.Random.CaptureState();
            FailIf(rng.Calls - seed.Calls != rom.RandomCalls || rng.Rng1 != rom[0xff94] || rng.Rng2 != rom[0xff95],
                $"{game} Blue Crow flock update {tick}: native RNG differs.");
        });
        FailIf(entities.Entities<CrowCharacter>().Count(crow => crow.Visible) != 3,
            $"{game} Blue Crows must not impose the ordinary-crow limit on each other.");
        entities.EnableLinkCollisionsAndMenu();
        link.EndCutsceneControl();
    }

    // Exercise the common perched handler with actual imported variants
    // and original fixed-object parsing, independent of room availability.
    private static void CheckPerchedCrowFixture(FrontendValidationRoot root, LinkCollisionRom graphics, bool batched, int id)
    {
        const int at = 0xd080;
        const byte x = 72, y = 40;
        var session = root._gameplaySession!;
        var game = session.Rooms.RuntimeState.Game;
        string context = $"{game} ENEMY ${id:x2}:$00 fixed placement fixture";
        var entities = session.Entities;
        var link = root._scene.Player;
        entities.Clear();
        link.WarpTo(new(88, 72));
        link.BeginCutsceneControl();
        entities.DisableLinkCollisionsAndMenu();
        var seed = entities.Random.CaptureState();
        var rom = SharedNativeEnemyReference(session.Rooms, link, id);
        rom[0xff94] = seed.Rng1;
        rom[0xff95] = seed.Rng2;
        rom.ParseObjectStream([0xf7, 0, (byte)id, 0, y, x, 0xff]);
        rom[0xcd00] = 1;
        var room = session.Rooms.CurrentRoom;
        var row = new RoomObjectRecord(0, room.Id, 0, RoomObjectKind.FixedEnemy, id, 0, 0, 1, y, x,
            room.GetPackedPosition(new(x, y)), 0xff) { SourceOverride = context };
        EnemyPlacementReservations.BeginRoomParse(session.Rooms.RuntimeState);
        AddCrowFixtureActor(root, row, 0);
        var crow = entities.Entities<CrowCharacter>().Single();
        FailIf(crow.Record.Id != id || crow.Health != rom[at + 0x29] || crow.Visible,
            $"{context}: native state-zero initialization must begin at allocation.");
        var allocation = TasObjectSlots.CaptureSlot(session, link, true, "enemy", 0);
        FailIf(allocation.fields["diagnostic_var3d"] is not byte initialRandom || initialRandom != 0,
            $"{context}: uninitialized Crow diagnostic must retain its zero byte representation.");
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
                crow.Health != rom[at + 0x29] || crow.Animation.RemainingUpdates != rom[at + 0x20] ||
                rng.Calls - seed.Calls != rom.RandomCalls || rng.Rng1 != rom[0xff94] || rng.Rng2 != rom[0xff95],
                $"{context} update {tick} state {crow.SourceState}/{rom[at + 4]} or charge differs.");
            var observed = TasObjectSlots.CaptureSlot(session, link, true, "enemy", 0);
            FailIf(observed.fields["diagnostic_var3d"] is not byte initial || initial != rom[at + 0x3d],
                $"{context}: update {tick} retained initial native RNG diagnostic differs.");
            CompareObjectPixels(game, rom, graphics, crow.CurrentDrawTexture, crow.Animation.CurrentOffset,
                at, context, tileBase: crow.Record.TileBase);
        });
        FailIf(crow.State != CrowState.Charging, $"{context} did not launch.");
        entities.EnableLinkCollisionsAndMenu();
        link.EndCutsceneControl();
        var adapter = entities.EntityAdapters<CrowRoomEntity>().Single();
        FailIf(adapter is not IPostObjectMeleeCollisionRoomEntity,
            $"{context}: sword scans must follow enemy movement.");

        // Declare an overlapping Link at the real charged Crow's logical
        // location and run the original post-object collision scan. JUST_HIT
        // from body contact suppresses exactly the next Crow handler visit.
        link.WarpTo(crow.Position);
        rom.Word(0xd00a, (int)(link.PrecisePosition.Y * 256));
        rom.Word(0xd00c, (int)(link.PrecisePosition.X * 256));
        rom[0xd02b] = 0;
        rom[0xcbca] = 0;
        rom.CheckEnemyAndPartCollisions();
        adapter.HandleLinkContact(link);
        FailIf(!crow.NativeHitPending || (rom[at + 0x2a] & 0x80) == 0,
            $"{context}: native Link contact must publish JUST_HIT without sword damage.");
        var spawns = new List<RoomEntitySpawn>();
        void CompareHit(string phase)
        {
            FailIf(crow.Health != rom[at + 0x29] ||
                crow.NativeHitPending != ((rom[at + 0x2a] & 0x80) != 0) ||
                crow.KnockbackCounter != rom[at + 0x2d] ||
                unchecked((byte)crow.InvincibilityCounter) != rom[at + 0x2b] ||
                crow.PrecisePosition != new Vector2(rom.Word(at + 12), rom.Word(at + 10)) / 256,
                $"{context}: {phase} health, hit latch or recoil position differs.");
        }
        CompareHit("body collision");
        rom.AdvanceEnemies(startFrame + ++tick);
        adapter.UpdateFrame(new(link, startFrame + tick, false), spawns);
        CompareHit("body JUST_HIT visit");

        // Test a real sword collision after the body-hit latch is consumed.
        link.WarpTo(new(120, 120));
        rom.Word(0xd00a, 120 * 256);
        rom.Word(0xd00c, 120 * 256);
        Vector2 origin = crow.Position + Vector2.Left * 2;
        rom.CheckDeclaredItemCollision(ItemCollisionType.L1Sword, 2, origin, crow.Z, 6, ItemId.Sword);
        FailIf(!adapter.ApplyMeleeItemCollision(ItemCollisionType.L1Sword,
            new Rect2(origin - new Vector2(6, 6), new(12, 12)), origin, 2, spawns),
            $"{context}: source sword contact rejected.");
        CompareHit("sword collision");
        rom.AdvanceEnemies(startFrame + ++tick);
        adapter.UpdateFrame(new(link, startFrame + tick, false), spawns);
        CompareHit("sword JUST_HIT visit");
    }
    private static void AddCrowFixtureActor(FrontendValidationRoot root, RoomObjectRecord row, int slot)
    {
        var session = root._gameplaySession!;
        var room = session.Rooms.CurrentRoom;
        var entities = session.Entities;
        if (session.Rooms.RuntimeState.Game != OracleGame.Ages || row.Id != EnemyId.BlueCrow)
        {
            foreach (var actor in entities.PlaceRoomObject(row, room, EnemyPlacementContext.Unrestricted))
                entities.AddEntity(actor);
            return;
        }
        // Ages has no placed/native-spawned Blue Crow; do not make up a
        // registry entry. Stage the shared actor from its imported ROM
        // definition against the original native handler.
        string pack = session.Rooms.AssetRoot;
        if (!CrowDatabase.For(pack).TryGet(row.Id, row.SubId, out var record))
            throw new InvalidOperationException("Missing the imported Ages Blue Crow definition.");
        var crow = new CrowCharacter();
        crow.Initialize(record, room, new(row.X, row.Y), entities.Random,
            () => entities.Entities<CrowCharacter>().Count(actor => actor.Record.Id == EnemyId.Crow && actor.OccupiesAttackLane));
        var combat = new EnemyCombatSourceDescriptor(pack, row.Id, row.SubId,
            ObjectCollisionDatabase.For(pack).EnemyMode(row.Id), row.Flags, 0, row.Source);
        var entity = new CrowRoomEntity(crow, combat, root._sound.PlaySound, entities);
        entities.EnemySlots.Bind(entity, slot);
        entities.AddEntity(entity);
    }

}

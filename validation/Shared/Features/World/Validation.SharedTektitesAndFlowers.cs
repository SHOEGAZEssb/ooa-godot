namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedTektitesAndFlowersRom()
    {
        LoadValidationRoom(0, 0x60);
        ComparePlacedTektiteOrFlower(_gameplaySession!.Rooms, _entities, _player, EnemyId.Tektite, 0, StepAges);
        LoadValidationRoom(5, 0x23);
        ComparePlacedTektiteOrFlower(_gameplaySession.Rooms, _entities, _player, EnemyId.WaterTektite, 0, StepAges);
        _inventory.AssignAnimalCompanion(0x0c); // Dimitri's Nuun Highlands has ordinary flowers.
        LoadValidationRoom(0, 0x16);
        ComparePlacedTektiteOrFlower(_gameplaySession.Rooms, _entities, _player, EnemyId.GopongaFlower, 0, StepAges);

        var root = StartSeasonsAfterImpa(false);
        try
        {
            var session = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            foreach (var (room, season, id, subId) in new[] {
                (0x26, 0, EnemyId.Tektite, 0), (0x26, 0, EnemyId.Tektite, 1),
                (0xb3, 0, EnemyId.WaterTektite, 0), (0x47, 2, EnemyId.GopongaFlower, 0) })
            {
                session.LoadRoom(room, season);
                ComparePlacedTektiteOrFlower(session.Rooms, session.Entities, session.Link, id, subId,
                    (frames, check) => app.Step(frames, Vector2.Zero, afterUpdate: check));
            }
        }
        finally { root.Free(); }

        void StepAges(int frames, Action check) => StepGameplayUpdates(frames, Vector2.Zero, afterUpdate: check);
    }

    private static void ComparePlacedTektiteOrFlower(RoomSession rooms, RoomEntityManager entities, Player link, int id, int subId,
        Action<int, Action> step)
    {
        // keep one actual room placement so unrelated actors cannot consume its RNG.
        var target = entities.EnemySlots.OccupiedSlots().First(pair => pair.Entity.Node switch {
            TektiteCharacter t => t.Record.Id == id && t.Record.SubId == subId,
            WaterTektiteCharacter w => w.Record.Id == id,
            GopongaFlowerCharacter f => f.Record.Id == id,
            _ => false
        });
        foreach (var actor in entities.EntityAdapters<IRoomEntity>().Where(actor => actor != target.Entity).ToArray())
            entities.RetireEntity(actor);
        var enemy = (EnemyCharacter)target.Entity.Node;
        entities.DisableLinkCollisionsAndMenu();
        link.BeginCutsceneControl(owner: enemy);
        var rom = SharedNativeEnemyReference(rooms, link, id);
        int at = 0xd080 + 256 * target.Index;
        // The source placement fixture proves the actual initial byte.
        // Stage that same prior physical register before the behavior visit.
        FailIf(!entities.EnemySlots.NativeEnabledKnown(target.Index),
            "Native placed enemy must have an actual published enabled register.");
        rom[at] = rooms.RuntimeState.ReadWramByte(at);
        rom[at + 1] = (byte)id;
        rom[at + 2] = (byte)subId;
        FailIf(enemy.Animation.RemainingUpdates != rom[at + 0x20] ||
            enemy.AnimationParameter != rom[at + 0x21],
            "A native placed enemy must defer animation publication until its first object visit.");
        if (enemy is TektiteCharacter)
            FailIf(enemy.Health != rom[at + 0x29], "Tektite must remain at native allocation health before its first object update.");
        rom.Word(at + 10, (int)(enemy.Position.Y * 256));
        rom.Word(at + 12, (int)(enemy.Position.X * 256));
        var seed = entities.Random.CaptureState() with { Rng1 = 0x1c, Rng2 = 0x13 };
        entities.Random.RestoreState(seed);
        rom[0xff94] = seed.Rng1;
        rom[0xff95] = seed.Rng2;
        int ticks = 0;
        bool leapt = false, landed = false, rested = false, swamAgain = false, fired = false;
        string where = $"{rooms.SaveData.Game} room {rooms.ActiveGroup:x}:{rooms.CurrentRoom.Id:x2} ENEMY ${id:x2}:${subId:x2}";
        step(152, () =>
        {
            ticks++;
            rom.AdvanceEnemies(entities.FrameCounter);
            if (id == EnemyId.GopongaFlower) rom.AdvanceParts();
            var position = new Vector2(rom.Word(at + 12), rom.Word(at + 10)) / 256;
            FailIf(!entities.EnemySlots.NativeEnabledKnown(target.Index) || rooms.RuntimeState.ReadWramByte(at) != rom[at],
                $"{where} update {ticks}: retained enabled register differs.");
            FailIf(rom[at] == 0 || enemy.Position != position || enemy.Health != rom[at + 0x29],
                $"{where} update {ticks}: position {enemy.Position}/{position}, health {enemy.Health}/{rom[at + 0x29]}.");
            FailIf(enemy.Animation.RemainingUpdates != rom[at + 0x20] ||
                enemy.AnimationParameter != rom[at + 0x21] ||
                enemy.Animation.NativeAnimationPointer != rom.Word(at + 0x22),
                $"{where} update {ticks}: animation {enemy.AnimationIndex}:{enemy.Animation.RemainingUpdates}/{rom[at+0x20]}, " +
                $"parameter {enemy.AnimationParameter}/{rom[at+0x21]}.");
            int rawDamage = enemy switch
            {
                TektiteCharacter tektite => tektite.Record.RawDamage,
                WaterTektiteCharacter water => water.Record.RawDamage,
                GopongaFlowerCharacter flower => flower.Record.RawDamage,
                _ => throw new InvalidOperationException("Unexpected source actor.")
            };
            var source = (IDimitriMouthTarget)target.Entity;
            var identity = (INativeEnemyCombatState)target.Entity;
            FailIf(enemy.NativeCollisionRadiusY != rom[at + 0x26] ||
                enemy.NativeCollisionRadiusX != rom[at + 0x27] ||
                identity.NativeCollisionTypeByte != rom[at + 0x24] ||
                source.DimitriCollisionMode != rom[at + 0x25] || rawDamage != rom[at + 0x28] ||
                enemy.NativeStandardRandom != rom[at + 0x3d],
                $"{where} update {ticks}: live raw collision identity/mode, radii or damage differ.");
            switch (enemy)
            {
                case TektiteCharacter t:
                    FailIf((int)t.State != rom[at + 4] || t.Counter1 != rom[at + 6] || t.Counter2 != rom[at + 7] ||
                        t.Angle != rom[at + 9] || t.NativeSpeed != rom[at + 0x10] || t.ZFixed != unchecked((short)rom.Word(at + 14)) ||
                        t.SpeedZ != unchecked((short)rom.Word(at + 0x14)) || t.Gravity != rom[at + 0x30] ||
                        t.NativeMinimumWait != rom[at + 0x31] || t.NativeVisibleFlags != rom[at + 0x1a],
                        $"{where} update {ticks}: leap state {(int)t.State}/{rom[at + 4]}, Z {t.ZFixed}/{unchecked((short)rom.Word(at + 14))}.");
                    leapt |= t.ZFixed < 0;
                    landed |= leapt && t.State == TektiteState.Waiting;
                    break;
                case WaterTektiteCharacter w:
                    FailIf(w.State != rom[at + 4] || w.Counter != rom[at + 6] || w.Angle != rom[at + 9] ||
                        w.Speed != rom[at + 0x10] || w.NativeVisibleFlags != rom[at + 0x1a],
                        $"{where} update {ticks}: swim state, speed, direction or visibility differs.");
                    rested |= w.State == 9;
                    swamAgain |= rested && w.State == 8;
                    break;
                case GopongaFlowerCharacter f:
                    FailIf(f.State != rom[at + 4] || f.Counter != rom[at + 6],
                        $"{where} update {ticks}: flower state {f.State}/{rom[at + 4]}, counter {f.Counter}/{rom[at + 6]}.");
                    // observe the launch, eight-update delay, aim and first movement before Link contact.
                    if (ticks <= 122)
                    {
                        const int part = 0xd0c0;
                        var shot = entities.Entities<ZoraFireProjectile>().SingleOrDefault();
                        FailIf((shot is null) != (rom[part] == 0), $"{where} update {ticks}: projectile allocation differs.");
                        if (shot is null) break;
                        var actualShot = entities.PartSlots.OccupiedSlots().Single(slot => ReferenceEquals(slot.Entity.PresentationNode, shot));
                        FailIf(entities.PartSlots.ReadPublishedEnabled(actualShot.Entity) != rom[part],
                            $"{where} update {ticks}: actual fire projectile enable byte differs.");
                        FailIf(shot.PartId != rom[part + 1] || shot.SubId != rom[part + 2] ||
                            shot.State != rom[part + 4] || shot.Angle != rom[part + 9] ||
                            shot.Position != new Vector2(rom[part + 13], rom[part + 11]),
                            $"{where} update {ticks}: PART $31 state, aim or position differs.");
                        fired |= shot.State == 2;
                    }
                    break;
            }
            FailIf(entities.Random.Calls - seed.Calls != rom.RandomCalls || ValidationRng1(entities.Random) != rom[0xff94] ||
                ValidationRng2(entities.Random) != rom[0xff95], $"{where} update {ticks}: RNG stream differs.");
        });
        FailIf(id == EnemyId.Tektite && !landed || id == EnemyId.WaterTektite && !swamAgain ||
            id == EnemyId.GopongaFlower && !fired, $"{where}: expected a complete leap, swim/rest cycle or aimed shot.");
        if (enemy is TektiteCharacter land)
        {
            var boomerang = new BoomerangItem(rooms.RuntimeState, rooms.CurrentRoom, land.Position,
                8, land.ZHigh, () => 0, entities.OnSoundRequested, (_, _) => { });
            try
            {
                boomerang.UpdateFrame(link.Position, link.Position, 0);
                rom.CheckDeclaredItemCollision(boomerang.CollisionType, boomerang.Damage,
                    boomerang.Position, boomerang.ZHigh, (byte)(boomerang.CollisionBounds.Size.X / 2), ItemId.Boomerang);
                FailIf(rom[at + 0x2e] != EnemyDamageStatusDatabase.Shared.BoomerangStun.StunCounter,
                    $"{where}: the original boomerang must admit stun.");
                var response = ((IBoomerangCollisionRoomEntity)target.Entity)
                    .ApplyBoomerangCollision(boomerang, new List<RoomEntitySpawn>());
                FailIf(!response.Contact || !response.Returns || land.StunCounter != rom[at + 0x2e] ||
                    unchecked((byte)land.InvincibilityCounter) != rom[at + 0x2b],
                    $"{where}: actual shared boomerang collision must publish stun and return the item.");
                step(12, () =>
                {
                    rom.AdvanceEnemies(entities.FrameCounter);
                    FailIf(land.StunCounter != rom[at + 0x2e] ||
                        land.ZFixed != unchecked((short)rom.Word(at + 14)) ||
                        land.SpeedZ != unchecked((short)rom.Word(at + 0x14)) ||
                        land.Position != new Vector2(rom.Word(at + 12), rom.Word(at + 10)) / 256,
                        $"{where}: actual shared stun update differs.");
                });
            }
            finally { boomerang.Free(); }
        }
        if (enemy is WaterTektiteCharacter)
        {
            // same geometry and collision bytes in both games. Tile $f9 is
            // inside the native swim range in Ages and just below it in Seasons.
            Vector2 start = new(72, 72);
            for (int y = 56; y <= 88; y += 16)
            for (int x = 56; x <= 88; x += 16)
                rooms.CurrentRoom.SetPositionTileAndCollision(new(x, y), 0xf9, 0, 0);
            rom.CopyRoom(rooms.CurrentRoom);
            enemy.Position = start;
            rom.Word(at + 10, (int)start.Y * 256);
            rom.Word(at + 12, (int)start.X * 256);
            step(8, () =>
            {
                rom.AdvanceEnemies(entities.FrameCounter);
                var position = new Vector2(rom.Word(at + 12), rom.Word(at + 10)) / 256;
                FailIf(enemy.Position != position, $"{where}: tile $f9 swim position {enemy.Position}/{position}.");
            });
            FailIf((enemy.Position != start) != (rooms.SaveData.Game == OracleGame.Ages),
                $"{where}: expected tile $f9 to admit swimming only in Ages.");
        }
        link.EndCutsceneControl(enemy);
        entities.EnableLinkCollisionsAndMenu();
    }
}

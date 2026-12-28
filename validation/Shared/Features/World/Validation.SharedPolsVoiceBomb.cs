namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedPolsVoiceBombRom()
    {
        LoadValidationRoom(4, 0x65);
        _player.WarpTo(new(32, 32));
        Compare(_gameplaySession!.Rooms, _player, _entities,
            () => StepGameplayUpdates(1, Vector2.Zero));

        var root = StartSeasonsAfterImpa(false);
        try
        {
            var seasons = root._seasonsGameplay!;
            seasons.DebugTravel(4, 0x25);
            seasons.Link.WarpTo(new(32, 32));
            Compare(seasons.Rooms, seasons.Link, seasons.Entities,
                () => new ApplicationValidationFixture(root).Step(1, Vector2.Zero));
        }
        finally { root.Free(); }

        static void Compare(RoomSession rooms, Player link, RoomEntityManager entities, Action advance)
        {
            var actor = entities.Entities<PolsVoiceCharacter>()[0];
            var native = SharedNativeEnemyReference(rooms, link, EnemyId.PolsVoice);
            const int slot = 0xd080;
            native[slot] = 3;
            native[slot + 1] = EnemyId.PolsVoice;
            native[slot + 11] = (byte)actor.Position.Y;
            native[slot + 13] = (byte)actor.Position.X;
            FailIf(actor.Health != native[slot + 0x29] || !actor.InitializationPending || actor.Visible,
                $"{rooms.SaveData.Game} Pols Voice allocation must not publish health or animation before state zero.");
            advance();
            native.AdvanceEnemies(entities.FrameCounter);
            FailIf(actor.Health != native[slot + 0x29] || actor.Health != 3 || actor.InitializationPending || !actor.Visible,
                $"{rooms.SaveData.Game} Pols Voice health must publish on the first enemy dispatch.");
            int column = rooms.SaveData.Game == OracleGame.Ages ? 0x18 : 0x17;
            native.CheckDeclaredItemCollision(column, 2, actor.Position, 0);
            entities.AddEntity(new BombCollisionValidationEntity(actor.Position) { CollisionEnabled = true });
            entities.ResolvePostObjectCollisions(link);
            FailIf(actor.Health != 1 || actor.Health != native[slot + 0x29] ||
                actor.NativeHitPending != ((native[slot + 0x2a] & 0x80) != 0) ||
                actor.InvincibilityCounter != native[slot + 0x2b] || actor.KnockbackCounter != native[slot + 0x2d],
                $"{rooms.SaveData.Game} Pols Voice bomb column ${column:x2}: health {actor.Health}/{native[slot + 0x29]}, hit {actor.NativeHitPending}/${native[slot + 0x2a]:x2}, invincibility {actor.InvincibilityCounter}/{native[slot + 0x2b]}, recoil {actor.KnockbackCounter}/{native[slot + 0x2d]}.");
            CompareAirborneDrop(rooms, link, entities);
        }
    }

    private static void CompareAirborneDrop(RoomSession rooms, Player link, RoomEntityManager entities)
    {
        string game = rooms.SaveData.Game.ToString();
        entities.Clear();
        entities.DisableLinkCollisionsAndMenu();
        var room = rooms.CurrentRoom;
        Vector2 position = Enumerable.Range(2, room.HeightInTiles - 4)
            .SelectMany(y => Enumerable.Range(2, room.WidthInTiles - 4)
                .Select(x => new Vector2(x * 16 + 8, y * 16 + 8)))
            .Where(p => !room.IsSolid(p) && room.GetTerrainInfo(p).Hazard == HazardType.None)
            .OrderByDescending(p => p.DistanceSquaredTo(link.PrecisePosition)).First();
        link.Inventory.GiveTreasure(TreasureId.Bombs, 1);
        FailIf(!entities.TrySpawnEnemy(EnemyId.PolsVoice, 0, position, "Airborne Pols Voice native death fixture", out string error), error);
        var actor = entities.Entities<PolsVoiceCharacter>().Single();
        var native = SharedNativeEnemyReference(rooms, link, EnemyId.PolsVoice);
        const int enemy = 0xd080, part = 0xd0c0;
        native[enemy] = 1; native[enemy + 1] = EnemyId.PolsVoice;
        native.Word(enemy + 0x0a, (int)position.Y << 8);
        native.Word(enemy + 0x0c, (int)position.X << 8);
        native[0xcd00] = 1;
        var seed = entities.Random.CaptureState();
        native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;

        void Step()
        {
            int frame = entities.IncrementNativeFrameCounter();
            native.AdvanceEnemies(frame);
            native.AdvanceParts();
            using var pass = entities.RunObjectPass(FixedUpdateClock.UpdateDelta, link);
            while (pass.MoveNext()) { }
        }
        // Exercise the real jumping handler before publishing the instrument
        // signal on the admitted enemy pass, as at parent release.
        for (int visit = 0; visit < 100 && actor.ZHigh > -5; visit++)
        {
            Step();
            FailIf(actor.ZFixed != unchecked((short)native.Word(enemy + 0x0e)) ||
                (int)actor.State != native[enemy + 4],
                $"{game}: Pols Voice native airborne setup diverged on visit {visit}.");
        }
        int z = actor.ZHigh;
        FailIf(z > -5, $"{game}: fixture must kill a genuinely airborne Pols Voice.");
        var instrumentSource = entities.PlayingInstrumentSource;
        try
        {
            entities.PlayingInstrumentSource = () => 1;
            native.SetNativeByte(rooms.RuntimeState.FieldAddress("wLinkPlayingInstrument"), 1);
            Step();
        }
        finally
        {
            entities.PlayingInstrumentSource = instrumentSource;
            native.SetNativeByte(rooms.RuntimeState.FieldAddress("wLinkPlayingInstrument"), 0);
        }
        var puff = entities.Entities<EnemyDeathPuffEffect>().Single();
        FailIf(native[part + 1] != 2 || native[part + 2] != EnemyId.PolsVoice ||
            puff.ZHigh != unchecked((sbyte)native[part + 0x0f]) || puff.ZHigh != z,
            $"{game}: airborne death must copy the native Z high byte into PART_ENEMY_DESTROYED.");

        // Published Ages TAS rolls from $2d/$d7 choose bombs; both ROMs
        // dispatch the same row $a4 for Pols Voice. Stage these rolls
        // after death, before the puff's terminal decideItemDrop.
        var dropSeed = entities.Random.CaptureState() with { Rng1 = 0x2d, Rng2 = 0xd7 };
        entities.Random.RestoreState(dropSeed);
        native[0xff94] = dropSeed.Rng1; native[0xff95] = dropSeed.Rng2;
        for (int visit = 0; visit < 50 && native[part + 1] != 1; visit++) Step();
        var drop = entities.Entities<ItemDropEffect>().Single();
        FailIf(native[part + 1] != 1 || native[part + 2] != ItemDropDatabase.Bombs ||
            drop.SubId != ItemDropDatabase.Bombs || drop.State != DropState.Initializing ||
            drop.ZFixed != unchecked((short)native.Word(part + 0x0e)) || drop.ZFixed != z * 256,
            $"{game}: same-slot drop must retain the death puff's integer height before initialization.");
        for (int visit = 0; visit < 3; visit++)
        {
            Step();
            FailIf(drop.ZFixed != unchecked((short)native.Word(part + 0x0e)),
                $"{game}: inherited-height drop bounce diverged at visit {visit + 1}.");
        }
        entities.Clear();
    }
}

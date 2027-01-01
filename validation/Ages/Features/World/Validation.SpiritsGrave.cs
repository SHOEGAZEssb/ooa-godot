
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSpiritsGrave()
    {
        const double update = FixedUpdateClock.UpdateDelta;
        OracleRandomValidationSnapshot encounterRandom = CaptureOracleRandomForValidation();
        static bool IsGbcColor(Color color, int red, int green, int blue)
        {
            const float textureTolerance = 1.5f / 255.0f;
            return Mathf.Abs(color.R - red / 31.0f) <= textureTolerance &&
                Mathf.Abs(color.G - green / 31.0f) <= textureTolerance &&
                Mathf.Abs(color.B - blue / 31.0f) <= textureTolerance;
        }
        static int CountOpaquePixels(Image image)
        {
            int result = 0;
            for (int y = 0; y < image.GetHeight(); y++)
            for (int x = 0; x < image.GetWidth(); x++)
            {
                if (image.GetPixel(x, y).A > 0.1f)
                    result++;
            }
            return result;
        }
        int[] dungeonRooms = Enumerable.Range(0x10, 0x16).ToArray();
        byte[] originalFlags = dungeonRooms
            .Select(room => _saveData.GetRoomFlags(4, room))
            .ToArray();

        void RestoreFlags()
        {
            for (int index = 0; index < dungeonRooms.Length; index++)
            for (int bit = 0; bit < 8; bit++)
            {
                byte mask = (byte)(1 << bit);
                _saveData.SetRoomFlag(
                    4, dungeonRooms[index], mask,
                    (originalFlags[index] & mask) != 0);
            }
        }

        void PrepareRoom(int room)
        {
            _player.Visible = true;
            _player.EndCutsceneControl();
            _player.EndGetItemTwoHandPose();
            _entities.ClearRecentEnemyDefeats();
            LoadValidationRoom(4, room);
        }

        void StepEntities(int count = 1)
        {
            for (int frame = 0; frame < count; frame++)
            {
                _roomEvents.Get<DungeonEssenceEvent>().AdvancePaletteBeforeObjects();
                _entities.AdvanceEntityFrames(update, _player);
            }
        }

        var data = new SpiritsGraveDatabase();
        var visuals = new DungeonInteractionVisualDatabase(AgesGameContent.AssetRoot);
        var bosses = new DungeonBossDatabase(AgesGameContent.AssetRoot);
        var enemyData = new EnemyDatabase(AgesGameContent.AssetRoot);
        RoomObjectRecord fallingRope = enemyData.GetRoomObjects(4, 0x73)
            .Single(record => record.Id == 0x10);
        RoomObjectRecord linkedGhini = enemyData.GetRoomObjects(5, 0x99)
            .Single(record => record.Id == 0x17);
        DungeonInteractionVisual essenceGlow = visuals.Visual("essence-glow");
        AnimationDefinition essenceGlowAnimation =
            OracleGraphicsCache.GetAnimationDefinition(
                essenceGlow.Animations.Single());
        DungeonInteractionVisual energyBead = visuals.Visual("energy-bead");
        AnimationDefinition[] energyBeadAnimations = energyBead.Animations
            .Select(OracleGraphicsCache.GetAnimationDefinition)
            .ToArray();
        Image energyBeadSource = OracleGraphicsCache.LoadImage(
            AgesGameContent.AssetRoot + "gfx/spr_circlebeads.png");
        using Texture2D energyBeadFirstTexture =
            BuildUncachedOamTexture(
                energyBeadSource,
                energyBeadAnimations[0].Frames[0].EncodedOam,
                energyBead.TileBase,
                energyBead.Palette,
                sourceGrayscaleInverted: false);
        using Image energyBeadFirstImage = energyBeadFirstTexture.GetImage();
        int energyBeadFirstOpaquePixels =
            CountOpaquePixels(energyBeadFirstImage);
        int[][] expectedEnergyBeadDurations =
        [
            [6, 6, 5, 1],
            [6, 6, 5, 1],
            [6, 6, 5, 1],
            [6, 6, 6, 1],
            [6, 6, 5, 1],
            [6, 6, 5, 1],
            [6, 6, 5, 1],
            [6, 6, 6, 1],
            [6, 6, 6, 1],
            [6, 6, 5, 1],
            [6, 6, 5, 1],
            [6, 6, 5, 1],
            [6, 6, 6, 1],
            [6, 6, 5, 1],
            [6, 6, 5, 1],
            [6, 6, 5, 1]
        ];
        int nativeCount = dungeonRooms.Sum(
            room => data.GetRoomRecords(4, room).Count);
        FailIf(
            nativeCount != 17 ||
            data.GetRoomRecords(4, 0x20).Count != 7 ||
            enemyData.ImportedEnemy(EnemyId.BoomerangMoblin) is not { Health: 3, DamageQuarters: 2 } ||
            enemyData.ImportedEnemy(EnemyId.ArrowMoblin) is not { Health: 3, DamageQuarters: 2 } ||
            enemyData.ImportedEnemy(EnemyId.Rope) is not { Health: 2, DamageQuarters: 2 } ||
            enemyData.ImportedEnemy(EnemyId.Ghini) is not { Health: 10, DamageQuarters: 2 } ||
            enemyData.ImportedEnemy(EnemyId.Wallmaster) is not { Health: 5, DamageQuarters: 2 } ||
            !enemyData.TryGetImportedEnemyDefinition(fallingRope, out _) ||
            !enemyData.TryGetImportedEnemyDefinition(linkedGhini, out _) ||
            bosses.Enemy(AgesEnemyId.GiantGhiniChild) is not
                { Health: 2, DamageQuarters: 0, SourceGrayscaleInverted: false } ||
            bosses.Enemy(AgesEnemyId.GiantGhini) is not
                { Health: 12, DamageQuarters: 1, SourceGrayscaleInverted: false } ||
            bosses.Enemy(AgesEnemyId.PumpkinHead) is not { Health: 8, DamageQuarters: 2 } ||
            visuals.Visual("colored-cube").Animations.Length != 30 ||
            visuals.Visual("colored-cube").SourceGrayscaleInverted ||
            energyBead is not
                {
                    Sprites: ["spr_circlebeads"],
                    TileBase: 0,
                    Palette: 4,
                    SourceGrayscaleInverted: false,
                    Animations.Length: 16
                } ||
            energyBeadFirstOpaquePixels != 100 ||
            energyBeadAnimations.Where((animation, index) =>
                animation.Frames.Length != 4 ||
                !animation.Frames
                    .Select(frame => frame.Duration)
                    .SequenceEqual(expectedEnergyBeadDurations[index]) ||
                !animation.Frames
                    .Select(frame => frame.Parameter)
                    .SequenceEqual([0, 0, 0, 0xff]))
                .Any() ||
            enemyData.MoblinBoomerang is not
                { TileBase: 10, Palette: 4, Animations.Length: 1 } ||
            visuals.Visual("pumpkin-projectile").Animations.Length != 1 ||
            essenceGlow is not
                {
                    Sprites: ["spr_pedestal_flame_crystal"],
                    TileBase: 6,
                    Palette: 4,
                    SourceGrayscaleInverted: true
                } ||
            essenceGlowAnimation.Frames.Length != 4 ||
            essenceGlowAnimation.LoopStart != 0 ||
            essenceGlowAnimation.Frames.Any(frame => frame.Duration != 2) ||
            !essenceGlowAnimation.Frames
                .Select(frame => frame.Parameter)
                .SequenceEqual([0, 1, 0, 1]) ||
            essenceGlowAnimation.Frames.Any(
                frame => frame.EncodedOam.Split(';').Length != 8) ||
            !IsGbcColor(visuals.CubePalettes[6][1], 0x1b, 0x00, 0x00) ||
            !IsGbcColor(visuals.CubePalettes[6][2], 0x03, 0x10, 0x1f) ||
            !IsGbcColor(visuals.CubePalettes[7][1], 0x03, 0x10, 0x1f) ||
            !IsGbcColor(visuals.CubePalettes[7][2], 0x1f, 0x16, 0x06) ||
            !data.EssenceMessage.Contains("Eternal Spirit", StringComparison.Ordinal),
            "Spirit's Grave native object/enemy/visual contract is incomplete.");

        var chests = new ChestDatabase(AgesGameContent.AssetRoot);
        (int Room, int Position, string Treasure)[] expectedChests =
        {
            (0x15, 0x5a, "TREASURE_OBJECT_GASHA_SEED_01"),
            (0x16, 0x17, "TREASURE_OBJECT_SMALL_KEY_03"),
            (0x1a, 0x2c, "TREASURE_OBJECT_SMALL_KEY_03"),
            (0x1c, 0x59, "TREASURE_OBJECT_RING_0e"),
            (0x1d, 0x53, "TREASURE_OBJECT_COMPASS_02"),
            (0x1f, 0x73, "TREASURE_OBJECT_RING_04"),
            (0x23, 0x16, "TREASURE_OBJECT_BOSS_KEY_03"),
            (0x25, 0x12, "TREASURE_OBJECT_MAP_02")
        };
        foreach ((int room, int position, string treasure) in expectedChests)
        {
            FailIf(
                !chests.TryGetRecord(4, room, position, out ChestRecord chest) ||
                chest.TreasureObject != treasure,
                $"Spirit's Grave chest 4:{room:x2}/${position:x2} is not {treasure}.");
        }

        // tile $69 action $8c must persist the left flag in 4:1d and right flag in neighbor 4:1c before
        // SND_SOLVEPUZZLE and Ember deletion. Otherwise re-entry restores the wall.
        var breakables = new BreakableTileDatabase(AgesGameContent.AssetRoot);
        FailIf(
            !breakables.TryGet(
                2, 0x69,
                out BreakableTileRecord burnableWall) ||
            burnableWall.RoomFlagAction != 0x8c ||
            burnableWall.Replacement != 0x37 ||
            burnableWall.Effect != 0xdf ||
            burnableWall.GashaMaturity != 50,
            "Spirit's Grave burnable wall $69 did not retain its imported " +
            "$8c linked-room flag, $37 replacement, $df effect, and 50 maturity.");
        _saveData.SetRoomFlag(4, 0x1d, 0x08, false);
        _saveData.SetRoomFlag(4, 0x1c, 0x02, false);
        PrepareRoom(0x1d);
        Vector2 burnableWallCenter = new(0x08, 0x58);
        FailIf(
            _currentRoom.GetMetatile(burnableWallCenter) != 0x69 ||
            !_currentRoom.IsSolid(burnableWallCenter),
            "Room 4:1d did not begin with the solid left burnable wall $69.");
        int maturityBeforeWall = _saveData.GashaMaturity;
        _sound.ClearPlayRequestAudit();
        EmberSeedEffect wallSeed = _entities.Spawn<EmberSeedEffect>(
            new EmberSeedSpawn(
                burnableWallCenter + new Vector2(0, 10),
                Vector2I.Up, SeedSatchelDatabase.For(AgesGameContent.AssetRoot).Ember, 4));
        StepEntities(67);
        FailIf(
            !wallSeed.Finished ||
            _entities.Entities<EmberSeedEffect>().Count != 0 ||
            _currentRoom.GetMetatile(burnableWallCenter) != 0x37 ||
            _currentRoom.IsSolid(burnableWallCenter) ||
            !_saveData.HasRoomFlag(4, 0x1d, 0x08) ||
            !_saveData.HasRoomFlag(4, 0x1c, 0x02) ||
            _saveData.GashaMaturity != maturityBeforeWall + 50 ||
            _sound.PlayRequestsFor(SoundId.SndSolvePuzzle) != 1,
            "Burning room 4:1d's left exit did not terminate the Ember flame, " +
            "play SND_SOLVEPUZZLE, open tile $69->$37, and set both linked flags.");
        PrepareRoom(0x1c);
        PrepareRoom(0x1d);
        FailIf(
            _currentRoom.GetMetatile(burnableWallCenter) != 0x37 ||
            _currentRoom.IsSolid(burnableWallCenter),
            "Room 4:1d re-entry from the left did not apply flag $08's " +
            "persistent $69->$37 wall substitution.");

        // room 4:1d's right shutter is layout tile $79 without a placed door
        // controller. replaceShutterForLinkEntering still changes the crossed
        // tile to $a0 during the destination preload, before object parsing.
        Vector2 layoutShutterCenter = new(0xe8, 0x58);
        FailIf(
            _currentRoom.GetMetatile(layoutShutterCenter) != 0x79 ||
            !_currentRoom.IsSolid(layoutShutterCenter),
            "A direct room 4:1d load did not restore solid layout shutter $79.");
        PrepareRoom(0x1e);
        _player.WarpTo(new Vector2(0x06, 0x58));
        _transitions.BeginValidationScroll(_player, Vector2I.Left, 0x1d);
        FailIf(
            !_transitions.ScrollActive ||
            _currentRoom.Id != 0x1d ||
            _currentRoom.GetMetatile(layoutShutterCenter) != 0xa0 ||
            _currentRoom.IsSolid(layoutShutterCenter),
            "Scrolling from room 4:1e into 4:1d did not preload the crossed " +
            "right layout shutter $79 as non-solid floor $a0.");
        _transitions.UpdateScroll(1.0);
        FailIf(
            _transitions.ScrollActive ||
            _currentRoom.GetPackedPosition(_player.Position) != 0x5e ||
            _currentRoom.IsSolid(_player.Position),
            "Room 4:1d's right-entry scroll left Link stuck in shutter $79.");
        _saveData.WriteWramByte(AgesWramAddress.wGashaMaturity, (byte)maturityBeforeWall);
        _saveData.WriteWramByte(0xc660, (byte)(maturityBeforeWall >> 8));

        // every room in dungeon01 must parse completely. This catches a later
        // sub-ID accidentally being routed through a D1-only enemy handler.
        foreach (int room in dungeonRooms)
            PrepareRoom(room);

        PrepareRoom(0x17);
        FailIf(
            _entities.Entities<BoomerangMoblinCharacter>().Count != 2,
            "Room 4:17 did not create both boomerang Moblins.");
        int moblinRandomCalls = _entities.RandomCalls;
        StepEntities();
        FailIf(
            _entities.RandomCalls != moblinRandomCalls + 6,
            "Each Boomerang Moblin did not consume its common, duration and " +
            "cardinal-angle RNG values on its first object update.");
        _player.WarpTo(new Vector2(0x78, 0x78));
        for (int frame = 0;
             frame < 480 && _entities.Entities<MoblinBoomerangProjectile>().Count == 0;
             frame++)
        {
            StepEntities();
        }
        FailIf(
            _entities.Entities<MoblinBoomerangProjectile>() is not
            [{ Finished: false, Counter: 0x2d, SpeedRaw: ObjectSpeed.Speed200 }],
            "Room 4:17's Moblins did not create the imported rotating boomerang " +
            "with its state-0 $2d/SPEED_200 initialization.");
        MoblinBoomerangProjectile moblinBoomerang =
            _entities.Entities<MoblinBoomerangProjectile>().Single();
        moblinBoomerang.Position = (
            from y in Enumerable.Range(0, _currentRoom.HeightInTiles)
            from x in Enumerable.Range(0, _currentRoom.WidthInTiles)
            let center = new Vector2(x * 16 + 8, y * 16 + 8)
            where !_currentRoom.IsSolid(center) &&
                  center.DistanceTo(_player.Position) >= 16.0f
            select center).First();
        StepEntities();
        FailIf(
            moblinBoomerang.Counter != 0x2c || moblinBoomerang.SpeedRaw != 0x50 ||
            moblinBoomerang.Returning ||
            moblinBoomerang.CollisionBounds.Size != new Vector2(4, 4),
            "The Moblin boomerang did not begin its source 6-update " +
            $"gradual slowdown (counter=${moblinBoomerang.Counter:x2}, " +
            $"speed=${moblinBoomerang.SpeedRaw:x2}, returning=" +
            $"{moblinBoomerang.Returning}, bounds=" +
            $"{moblinBoomerang.CollisionBounds.Size}).");
        BoomerangMoblinCharacter struckMoblin =
            _entities.Entities<BoomerangMoblinCharacter>()[0];
        Rect2 moblinHitbox = struckMoblin.CollisionBounds.Grow(1.0f);
        int moblinHealthBeforeHit = struckMoblin.Health;
        _sound.ClearPlayRequestAudit();
        // A sword's collision is dispatched after the enemy object update;
        // the staged hit cannot change this Moblin during the earlier pass.
        _entities.ApplySwordHit(moblinHitbox,
            struckMoblin.Position + Vector2.Left * 16.0f, damage: 1);
        FailIf(struckMoblin.Health != moblinHealthBeforeHit ||
            _sound.PlayRequestsFor(SoundId.SndDamageEnemy) != 0,
            "The native post-object sword hit was applied before its collision pass.");
        _entities.ResolvePostObjectCollisions(_player);
        FailIf(struckMoblin.Health != moblinHealthBeforeHit - 1 ||
            !struckMoblin.NativeHitPending ||
            _sound.PlayRequestsFor(SoundId.SndDamageEnemy) != 1,
            "Room 4:17's ENEMY_BOOMERANG_MOBLIN did not request exactly " +
            "one SND_DAMAGE_ENEMY for an accepted ordinary sword hit.");
        _entities.ApplySwordHit(moblinHitbox,
            struckMoblin.Position + Vector2.Left * 16.0f, damage: 1);
        _entities.ResolvePostObjectCollisions(_player);
        FailIf(struckMoblin.Health != moblinHealthBeforeHit - 1 ||
            _sound.PlayRequestsFor(SoundId.SndDamageEnemy) != 1,
            "Room 4:17's invincible Boomerang Moblin accepted an immediate " +
            "second hit or replayed SND_DAMAGE_ENEMY.");

        PrepareRoom(0x1c);
        FailIf(_entities.Entities<RopeCharacter>().Count != 2, "Room 4:1c did not create both Ropes.");
        int ropeRandomCalls = _entities.RandomCalls;
        StepEntities();
        FailIf(
            _entities.RandomCalls != ropeRandomCalls + 2 ||
            _entities.Entities<RopeCharacter>().Any(rope => rope.Counter != 0),
            "D1 Ropes lost enemyStandardUpdate's one var3d RNG roll per state-0 enemy.");
        _player.WarpTo(new Vector2(-100, -100), recordSafe: false);
        List<RopeCharacter> ropes = _entities.Entities<RopeCharacter>();
        Vector2[] ropeStarts = ropes.Select(rope => rope.Position).ToArray();
        StepEntities();
        FailIf(
            _entities.RandomCalls != ropeRandomCalls + 2 ||
            ropes.Any(rope => rope.SpeedRaw != 0x0f) ||
            ropes.Where((rope, index) =>
                !Mathf.IsEqualApprox(
                    rope.Position.DistanceTo(ropeStarts[index]),
                    0.375f)).Any(),
            "D1 Ropes did not retain source SPEED_60 before their first charge ends.");

        // rope_state_chargeLink keeps its cardinal lock until the shared
        // side-view movement helper reports a wall. That collision immediately
        // restores SPEED_60, installs counter2=$40, and consumes one random
        // value through rope_changeDirection.
        RopeCharacter chargingRope = ropes[0];
        RopeCharacter idleRope = ropes[1];
        chargingRope.Position = new Vector2(0x38, 0x38);
        idleRope.Position = new Vector2(0x78, 0x48);
        _player.WarpTo(new Vector2(0x00, 0x42), recordSafe: false);
        Vector2 chargeStart = chargingRope.Position;
        chargingRope.UpdateFrame(_player.Position);
        FailIf(
            chargingRope.State != RopeState.Charging ||
            chargingRope.Angle != 0x18 ||
            chargingRope.SpeedRaw != 0x32 ||
            chargingRope.Position != chargeStart,
            "A room 4:1c Rope did not acquire Link to the left without moving " +
            "on the source lock-on update.");

        _player.WarpTo(new Vector2(0xc8, 0x78), recordSafe: false);
        int chargeRandomCalls = _entities.RandomCalls;
        int chargeUpdates = 0;
        while (chargingRope.State == RopeState.Charging &&
               chargeUpdates < 64)
        {
            chargingRope.UpdateFrame(_player.Position);
            chargeUpdates++;
            FailIf(
                chargingRope.State == RopeState.Charging &&
                chargingRope.Angle != 0x18,
                "A charging Rope retargeted after its source cardinal lock.");
        }
        FailIf(
            chargingRope.State != RopeState.Wandering ||
            chargingRope.Cooldown != 0x40 ||
            chargingRope.SpeedRaw != 0x0f ||
            chargingRope.Counter is < 0x70 or > 0xe0 ||
            (chargingRope.Counter & 0x0f) != 0 ||
            _entities.RandomCalls != chargeRandomCalls + 1,
            "Room 4:1c's Rope did not leave its charge on wall collision, " +
            "restore SPEED_60/counter2 $40, and run rope_changeDirection once " +
            $"(state={chargingRope.State}, cooldown=${chargingRope.Cooldown:x2}, " +
            $"speed=${chargingRope.SpeedRaw:x2}, counter=${chargingRope.Counter:x2}, " +
            $"rng={_entities.RandomCalls - chargeRandomCalls}, " +
            $"updates={chargeUpdates}, position={chargingRope.Position}).");

        // dungeon metatile $16 uses breakable mode $28, whose effect byte
        // creates INTERAC_ROCKDEBRIS $06 at the broken tile center. Its state
        // 0 requests SND_BREAK_ROCK before the 4/4/4/4/terminal animation.
        Vector2 rockCenter = new(0x78, 0x38);
        _player.WarpTo(new Vector2(0x78, 0x46), recordSafe: false);
        _sound.ClearPlayRequestAudit();
        bool wasRock = _currentRoom.GetMetatile(rockCenter) == 0x16;
        bool brokeRock = _combat.ApplySwordTileHit(
            _player, direction: 0, swordPoke: false);
        RockDebrisEffect rockDebris =
            _entities.Entities<RockDebrisEffect>().SingleOrDefault()!;
        FailIf(
            !wasRock || !brokeRock ||
            _currentRoom.GetMetatile(rockCenter) != 0xa0 ||
            rockDebris is null,
            "Room 4:1c's metatile $16 did not break to $a0 and create " +
            "INTERAC_ROCKDEBRIS $06.");
        using (Image firstRockDebrisFrame = rockDebris.CurrentTexture.GetImage())
        {
            ulong firstRockDebrisHash =
                OracleGraphicsCache.PixelHash(firstRockDebrisFrame);
            FailIf(
                rockDebris.Position != rockCenter ||
                firstRockDebrisHash != 0x12f5a6fa793c2798UL,
                "INTERAC_ROCKDEBRIS $06 did not use its tile-centered " +
                "first four-chip OAM frame " +
                $"(position={rockDebris.Position}, hash={firstRockDebrisHash:x16}).");
        }
        StepEntities();
        FailIf(
            rockDebris.ElapsedUpdates != 1 ||
            rockDebris.AnimationFrame != 0 ||
            _sound.PlayRequestsFor(SoundId.SndBreakRock) != 1,
            "INTERAC_ROCKDEBRIS state 0 did not request SND_BREAK_ROCK " +
            "without advancing animation 0.");
        for (int frame = 1; frame <= 4; frame++)
        {
            StepEntities(4);
            FailIf(
                rockDebris.AnimationFrame != frame || rockDebris.Finished,
                $"INTERAC_ROCKDEBRIS did not enter animation frame {frame} " +
                $"after {frame * 4} state-1 updates.");
        }
        FailIf(
            (rockDebris.CurrentParameter & 0x80) == 0 ||
            rockDebris.ElapsedUpdates != 17,
            "INTERAC_ROCKDEBRIS did not expose terminal parameter $ff " +
            "after its four 4-update frames.");
        StepEntities();
        FailIf(
            !rockDebris.Finished ||
            rockDebris.ElapsedUpdates != 18 ||
            _entities.Entities<RockDebrisEffect>().Count != 0 ||
            _sound.PlayRequestsFor(SoundId.SndBreakRock) != 1,
            "INTERAC_ROCKDEBRIS did not delete one update after its " +
            "terminal frame without replaying SND_BREAK_ROCK.");

        PrepareRoom(0x1e);
        FailIf(
            _entities.Entities<GhiniCharacter>().Count != 1 ||
            _entities.Entities<EnemySmallKeyRoomEntity>().Count != 1,
            "Room 4:1e did not create its Ghini and native falling-key reward.");
        GhiniCharacter ghini = _entities.Entities<GhiniCharacter>().Single();
        int ghiniRandomCalls = _entities.RandomCalls;
        StepEntities();
        FailIf(
            _entities.RandomCalls != ghiniRandomCalls + 1 ||
            ghini.State != GhiniState.Choosing,
            "The room 4:1e Ghini must consume exactly its common var3d RNG during source state 0.");
        StepEntities();
        FailIf(
            _entities.RandomCalls != ghiniRandomCalls + 2 ||
            ghini.State != GhiniState.Moving,
            "The room 4:1e Ghini did not choose its route in state 8 on the next update.");
        int ghiniAngleBeforeBounce = ghini.Angle;
        ghini.Position = ghiniAngleBeforeBounce switch
        {
            0x00 => new Vector2(0x50, 3.75f),
            0x08 => new Vector2(_currentRoom.Width - 6.25f, 0x40),
            0x10 => new Vector2(0x50, _currentRoom.Height - 6.25f),
            _ => new Vector2(5.75f, 0x40)
        };
        StepEntities();
        int expectedGhiniBounceAngle = ghiniAngleBeforeBounce switch
        {
            0x00 => 0x10,
            0x08 => 0x18,
            0x10 => 0x00,
            _ => 0x08
        };
        FailIf(
            ghini.Angle != expectedGhiniBounceAngle ||
            ghini.AnimationIndex != (expectedGhiniBounceAngle < 0x10 ? 1 : 0),
            "The D1 Ghini did not update its facing animation after the source " +
            "screen-boundary bounce.");
        _sound.ClearPlayRequestAudit();
        // Ghini now uses the native post-object collision lane. Exercise the
        // actual shared item-column response rather than a pre-pass hit queue.
        var ghiniCollision = _entities.EntityAdapters<GhiniRoomEntity>().Single();
        var ghiniHitbox = new Rect2(Vector2.Zero, new Vector2(240, 176));
        var ghiniSpawns = new List<RoomEntitySpawn>();
        FailIf(
            !ghiniCollision.ApplyMeleeItemCollision(ItemCollisionType.L1Sword,
                ghiniHitbox, ghiniHitbox.GetCenter(), 2, ghiniSpawns) ||
            ghini.Health != 8 || !ghini.NativeHitPending ||
            _sound.PlayRequestsFor(SoundId.SndDamageEnemy) != 1,
            "The room 4:1e Ghini did not request SND_DAMAGE_ENEMY and publish JUST_HIT for an accepted sword hit.");
        StepEntities(21);
        FailIf(
            !ghiniCollision.ApplyMeleeItemCollision(ItemCollisionType.L1Sword,
                ghiniHitbox, ghiniHitbox.GetCenter(), 20, ghiniSpawns) ||
            !ghini.PendingKnockbackDeath || !ghini.NativeHitPending ||
            _sound.PlayRequestsFor(SoundId.SndDamageEnemy) != 2,
            "The room 4:1e Ghini did not retain its collision-effect sound and native lethal recoil status.");
        while (ghini.KnockbackCounter > 0)
            ghini.UpdateFrame();
        ghini.UpdateFrame();
        StepEntities();
        FailIf(_entities.Entities<GroundTreasurePickup>().Count != 0 || _entities.RoomEnemyCount != 1,
            "Room 4:1e must retain the Ghini's count through death-puff transfer before spawning its key.");
        for (int i = 0; _entities.RoomEnemyCount != 0 && i < 24; i++) StepEntities();
        StepEntities();
        FailIf(
            _entities.Entities<GroundTreasurePickup>() is not
            [{
                Record:
                {
                    TreasureObject: "TREASURE_OBJECT_SMALL_KEY_01",
                    GrabMode: TreasureGrabMode.NoChange,
                    InventoryWrite:
                        GroundTreasureInventoryWrite.TreasureObject,
                    RoomFlagTiming:
                        GroundTreasureRoomFlagTiming.OnActivation,
                    DialogueTiming:
                        GroundTreasureDialogueTiming.BeforeGrab,
                    CompletionOwner:
                        GroundTreasureCompletionOwner.SharedInteraction
                }
            }],
            "Room 4:1e did not spawn its above-screen two-bounce small " +
            "key after the Ghini's counted death puff completed.");
        GroundTreasurePickup fallingKey =
            _entities.Entities<GroundTreasurePickup>().Single();
        _player.WarpTo(new Vector2(0xd8, 0x98), recordSafe: false);
        for (int frame = 0;
             frame < 300 && fallingKey.State != PickupState.Waiting;
             frame++)
        {
            StepEntities();
        }
        FailIf(
            fallingKey.State != PickupState.Waiting,
            "Room 4:1e's small key did not finish its source two-bounce fall.");
        int keysBeforePickup = _inventory.GetDungeonSmallKeys(1);
        _sound.ClearPlayRequestAudit();
        _player.WarpTo(fallingKey.Position, recordSafe: false);
        StepGameplayUpdates(1, Vector2.Zero);
        FailIf(
            _inventory.GetDungeonSmallKeys(1) != keysBeforePickup + 1 ||
            _sound.PlayRequestsFor(SoundId.SndGetSeed) != 1 ||
            _sound.PlayRequestsFor(SoundId.SndGetItem) != 0,
            "Room 4:1e's touched key did not request its SND_GETSEED " +
            "collection behavior without a held-item sound.");
        StepGameplayUpdates(1, Vector2.Zero);
        FailIf(
            !fallingKey.Finished || fallingKey.Held ||
            _sound.PlayRequestsFor(SoundId.SndGetItem) != 0 ||
            (_runtimeState.ReadField("wDisabledObjects") & 1) != 0 ||
            _runtimeState.ReadField("wLinkForceState") != 0,
            "Room $4:$1e's grab-mode-zero small key must delete without interrupting Link's normal state.");

        _saveData.SetRoomFlag(4, 0x1b, OracleSaveData.RoomFlag80, false);
        PrepareRoom(0x1b);
        var torchScript = _entities.EntityAdapters<AgesDungeonScriptRoomEntity>().Single();
        StepEntities(2);
        var torches = _entities.Entities<LightableTorchRoomEntity>().ToArray();
        FailIf(torches.Length != 2 || !torches.All(torch => torch.Initialized) ||
            !torches.Select(torch => torch.PackedPosition).SequenceEqual(new[] { 0x1a, 0x1c }),
            "The original torch-stair script must allocate both shared PART $06 objects in layout order.");
        var directSpawns = new List<RoomEntitySpawn>();
        foreach (var torch in torches)
        {
            FailIf(torch.ApplySeedHit(torch.CollisionBounds, torch.Position, ItemId.EmberSeed, directSpawns) != SeedHitResult.Consume,
                $"Room 4:1b torch ${torch.PackedPosition:x2} rejected an Ember collision.");
            StepEntities();
        }
        FailIf(torchScript.Finished || torches.Any(torch => !torch.Finished),
            "Both torches must retire before the script completes its native reward commands.");
        StepEntities(3);
        FailIf(!torchScript.Finished || torches.Any(torch => !torch.Finished) ||
            !_saveData.HasRoomFlag(4, 0x1b, OracleSaveData.RoomFlag80) ||
            _currentRoom.GetMetatile(new Vector2(0xb8, 0x28)) != 0x45 ||
            _entities.Entities<StationaryDebrisEffect>().Count != 1,
            "Room 4:1b did not light both physical torch parts and reveal its persistent staircase through the native script.");

        var warps = new WarpDatabase(AgesGameContent.AssetRoot);
        _saveData.SetRoomFlag(4, 0x10, OracleSaveData.RoomFlagItem, false);
        _player.WarpTo(new Vector2(0xb8, 0x28), recordSafe: false);
        FailIf(
            !TryGetResolvedTileWarp(warps,
                4, _currentRoom, 0x2b, 0x45, out Warp braceletStairs) ||
            braceletStairs is not
                { DestinationGroup: 6, DestinationRoom: 0x10,
                  DestinationPosition: 0x02, DestinationTransition: WarpDestinationTransition.EnterScreen } ||
            !_world.HasRoom(6, 0x10) ||
            !_transitions.CheckTileWarp(_player),
            "Room 4:1b's revealed `$45 staircase did not start its source warp to 6:10.");
        for (int frame = 0; frame < 120 && _transitions.IsTransitioning; frame++)
            StepGameplayUpdates(1, Vector2.Zero);
        // the real arrival visits objects before control returns. The script
        // may already have handed off ownership to the placed Bracelet.
        bool braceletAdmitted = _entities.EntityAdapters<DungeonScriptRoomEntity>().Count() == 1 ||
            _entities.Entities<GroundTreasurePickup>().Any(item => item.Record.TreasureObject == "TREASURE_OBJECT_BRACELET_00");
        FailIf(
            _transitions.IsTransitioning ||
            _rooms.ActiveGroup != 6 || _currentRoom.Id != 0x10 ||
            _currentRoom.Group != 6 || _currentRoom.TilesetId != 0x4c ||
            (_currentRoom.TilesetFlags & 0x20) == 0 ||
            _rooms.CurrentDungeonIndex != 1 ||
            !braceletAdmitted ||
            !TryGetResolvedEdgeWarp(warps,
                6, 0x10, Vector2I.Up, new Vector2(0x28, 0),
                out Warp braceletReturn) ||
            braceletReturn is not
                { DestinationGroup: 4, DestinationRoom: 0x1b,
                  DestinationPosition: 0x2b },
            $"The 4:1b staircase did not load the Bracelet room with its return warp. " +
            $"Room={_rooms.ActiveGroup:x1}:{_currentRoom.Id:x2}, fading={_transitions.IsTransitioning}, " +
            $"tileset={_currentRoom.TilesetId:x2}, flags={_currentRoom.TilesetFlags:x2}, dungeon={_rooms.CurrentDungeonIndex}, bracelet={braceletAdmitted}.");

        StepEntities(3);
        FailIf(
            _entities.Entities<GroundTreasurePickup>() is not
            [{
                State: PickupState.Waiting,
                Position: { X: 0x58, Y: 0x58 },
                Record:
                {
                    // INTERAC $60 resolves the active side room. Groups $06 and $04 share flags.
                    Group: 6,
                    Room: 0x10,
                    TreasureObject: "TREASURE_OBJECT_BRACELET_00",
                    InventoryWrite:
                        GroundTreasureInventoryWrite.TreasureObject,
                    RoomFlagTiming:
                        GroundTreasureRoomFlagTiming.OnActivation,
                    DialogueTiming:
                        GroundTreasureDialogueTiming.BeforeGrab,
                    CompletionOwner:
                        GroundTreasureCompletionOwner.SharedInteraction
                }
            }],
            "Side-scrolling room 6:10 did not create the source-positioned " +
            "collectible TREASURE_OBJECT_BRACELET_00 reward.");

        var sideScroll = new SideScrollPlayerDatabase(AgesGameContent.AssetRoot);
        SideScrollPlayerParameters sideParameters = sideScroll.Parameters;
        SideScrollTerrainState entranceTerrain =
            _terrain.GetSideScrollTerrain(new Vector2(0x28, 0x08));
        FailIf(
            sideScroll.TileType(0x18) != SideScrollTileType.Ladder ||
            sideScroll.TileType(0x19) !=
                (SideScrollTileType.Ladder | SideScrollTileType.LadderTop) ||
            sideScroll.TileType(0x1a) !=
                (SideScrollTileType.Ladder | SideScrollTileType.Water) ||
            sideScroll.TileType(0xf4) != SideScrollTileType.Hole ||
            sideParameters is not
            {
                Gravity: 0x24,
                ReducedGravity: 0x0e,
                MaximumFallSpeed: 0x0300,
                JumpSpeedZ: -0x0230,
                WaterExitSpeedZ: -0x01a0,
                NormalSpeed: 0x28,
                PlatformPushSpeed: 0x14,
                KnockbackSpeed: 0x32,
                IceVelocityInterval: 0x06,
                SwimSpeed: 0x14,
                FastSwimSpeed: 0x23,
                GroundWallMask: 0x30,
                CeilingWallMask: 0xc0,
                LandingHighMask: 0xf8,
                LandingHighOffset: 1,
                BelowTileOffset: 8,
                BottomBoundary: 0xa9,
                SpikeTile: 0x02,
                JumpSound: SoundId.SndJump,
                LandSound: SoundId.SndLand
            } ||
            !sideParameters.AnimationPhaseDurations.SequenceEqual([9, 9, 6]) ||
            entranceTerrain.ActiveTile != 0x18 ||
            entranceTerrain.BelowTile != 0x18 ||
            entranceTerrain.ActiveType != SideScrollTileType.Ladder ||
            entranceTerrain.BelowType != SideScrollTileType.Ladder,
            "Imported side-scrolling tile flags, active/below sampling, " +
            "8.8 gravity, collision masks, or jump/landing constants diverged.");

        // the left entrance ladder must retain full vertical input instead of
        // the ordinary side-view horizontal-only angle adjustment.
        _player.WarpTo(new Vector2(0x28, 0x08), recordSafe: false);
        _sound.ClearPlayRequestAudit();
        for (int frame = 0; frame < 32; frame++)
            _player.AdvanceSideScrollUpdateForValidation(Vector2.Down);
        FailIf(
            _player.PrecisePosition != new Vector2(0x28, 0x28) ||
            _player.SideScrollAirborne || !_player.SideScrollClimbing ||
            _player.SideScrollSpeedZ != 0 ||
            _sound.PlayRequestsFor(SoundId.SndLand) != 0,
            "D1's left side-view ladder did not move Link down exactly one " +
            "pixel per update without starting gravity.");

        // stepping into empty side-view space initializes speedZ at zero,
        // applies $24 gravity in 8.8 coordinates, ignores vertical input while
        // airborne, and snaps only the high Y byte to the floor's ninth pixel.
        _player.WarpTo(new Vector2(0x58, 0x48), recordSafe: false);
        _sound.ClearPlayRequestAudit();
        for (int frame = 0; frame < 16; frame++)
            _player.AdvanceSideScrollUpdateForValidation(Vector2.Up);
        FailIf(
            !_player.SideScrollAirborne ||
            _player.SideScrollSpeedZ != 0x0240 ||
            _player.SideScrollYFixed != 0x58e0 ||
            _sound.PlayRequestsFor(SoundId.SndLand) != 0,
            "Side-view falling did not preserve the source zero-speed " +
            "initial update, vertical-input lock, or $24 gravity sequence.");
        _player.AdvanceSideScrollUpdateForValidation(Vector2.Up);
        FailIf(
            _player.SideScrollAirborne ||
            _player.SideScrollSpeedZ != 0 ||
            _player.SideScrollYFixed != 0x5920 ||
            _player.PrecisePosition.Y != 0x59 + 0x20 / 256.0f ||
            _sound.PlayRequestsFor(SoundId.SndLand) != 1,
            "Side-view falling did not land on update 17 at Y $59.20 with " +
            "one SND_LAND request and a cleared speedZ.");

        // ITEM_FEATHER uses the side-view-only -$0230 launch. Ascent does not
        // call linkUpdateVelocity: it retains Link's existing SPEED_100 angle,
        // even after the direction button is released.
        _player.WarpTo(new Vector2(0x58, 0x59), recordSafe: false);
        _sound.ClearPlayRequestAudit();
        _player.AdvanceSideScrollUpdateForValidation(Vector2.Right);
        float jumpStartX = _player.PrecisePosition.X;
        _player.AdvanceSideScrollUpdateForValidation(
            Vector2.Right, startJump: true);
        FailIf(
            !_player.SideScrollAirborne ||
            _player.SideScrollSpeedZ != -0x020c ||
            _player.SideScrollYFixed != 0x56d0 ||
            _player.PrecisePosition.X != jumpStartX + 1 ||
            _player.SideScrollAngle != 0x08 ||
            _player.SideScrollSpeedRaw != 0x28 ||
            _player.SideScrollAnimationPhase != 0 ||
            _sound.PlayRequestsFor(SoundId.SndJump) != 1 ||
            _sound.PlayRequestsFor(SoundId.SndLand) != 0,
            "The side-view Feather launch did not use -$0230 speedZ, $24 " +
            "gravity, retained SPEED_100 momentum, jump animation, and SND_JUMP.");
        _player.AdvanceSideScrollUpdateForValidation(Vector2.Zero);
        FailIf(
            _player.PrecisePosition.X != jumpStartX + 2 ||
            _player.SideScrollAngle != 0x08 ||
            _player.SideScrollSpeedRaw != 0x28,
            "Side-view ascent did not retain Link's prior angle and speed " +
            "after directional input was released.");

        // exercise the complete dry route: descend the left ladder, cross the
        // lower corridor, climb the right ladder through its top tile, and
        // step onto the upper chamber floor beside the Bracelet.
        _player.WarpTo(new Vector2(0x28, 0x08), recordSafe: false);
        for (int frame = 0; frame < 160; frame++)
            _player.AdvanceSideScrollUpdateForValidation(Vector2.Down);
        FailIf(
            _player.PrecisePosition.Y != 0x89,
            $"D1's entrance ladder did not stop on the lower floor at Y $89 (actual={_player.PrecisePosition.Y}).");
        for (int frame = 0; frame < 200; frame++)
            _player.AdvanceSideScrollUpdateForValidation(Vector2.Right);
        float rightLadderX = _player.PrecisePosition.X;
        FailIf(
            rightLadderX is < 0xc8 or > 0xcc,
            $"D1's lower corridor did not stop Link on the right ladder (X={rightLadderX}).");
        for (int frame = 0; frame < 80; frame++)
            _player.AdvanceSideScrollUpdateForValidation(Vector2.Up);
        FailIf(
            _player.PrecisePosition.Y != 0x59,
            $"D1's right ladder/top clamp did not place Link at upper-floor Y $59 (actual={_player.PrecisePosition.Y}).");
        for (int frame = 0; frame < 160; frame++)
            _player.AdvanceSideScrollUpdateForValidation(Vector2.Left);
        FailIf(
            _player.PrecisePosition != new Vector2(0x54, 0x59),
            "D1's dry side-scrolling route did not stop beside the Bracelet " +
            $"at $54,$59 (actual={_player.PrecisePosition}).");

        // side groups never resolve an uncovered edge through the aliased D1
        // dungeon layout. Only the source edge-warp bit for the left top exit
        // may return to room 4:1b.
        _player.WarpTo(new Vector2(0xc8, 0x05), recordSafe: false);
        _player.Face(Vector2I.Up);
        StageAcceptedVerticalEdgeWarp(Vector2I.Up);
        FailIf(
            _transitions.IsTransitioning ||
            _rooms.ActiveGroup != 6 || _currentRoom.Id != 0x10,
            "Side room 6:10 treated its uncovered upper-right edge as a " +
            "top-down D1 neighbor.");
        _player.WarpTo(new Vector2(0x28, 0x05), recordSafe: false);
        _player.Face(Vector2I.Up);
        StageAcceptedVerticalEdgeWarp(Vector2I.Up);
        FailIf(
            !_transitions.IsTransitioning,
            "Side room 6:10 did not accept its imported upper-left return warp.");
        for (int frame = 0; frame < 120 && _transitions.IsTransitioning; frame++)
            UpdateRoomWarpTransition(update);
        FailIf(
            _transitions.IsTransitioning ||
            _rooms.ActiveGroup != 4 || _currentRoom.Id != 0x1b,
            "D1's side passage did not complete its edge-only return to room 4:1b.");

        PrepareRoom(0x20);
        ColoredCubeRoomEntity cube =
            _entities.Entities<ColoredCubeRoomEntity>().Single();
        StepEntities(); // source state0 publishes color/position and installs solidity.
        Image cubeImage = cube.CurrentTexture.GetImage();
        bool cubeHasBlue = false;
        bool cubeHasYellow = false;
        var cubeColors = new HashSet<uint>();
        for (int y = 0; y < cubeImage.GetHeight(); y++)
        for (int x = 0; x < cubeImage.GetWidth(); x++)
        {
            Color pixel = cubeImage.GetPixel(x, y);
            if (pixel.A > 0.1f)
                cubeColors.Add(pixel.ToRgba32());
            cubeHasBlue |= IsGbcColor(pixel, 0x03, 0x10, 0x1f);
            cubeHasYellow |= IsGbcColor(pixel, 0x1f, 0x16, 0x06);
        }
        FailIf(
            cube.Orientation != 5 || cube.Position != new Vector2(0xa8, 0x78) ||
            _entities.Entities<ColoredCubeFlameRoomEntity>().Count != 4 ||
            _entities.Entities<ColoredCubeSensorRoomEntity>().Count != 2 ||
            !cubeHasBlue || !cubeHasYellow ||
            cubeImage.GetPixel(8, 8).A > 0.1f ||
            cubeImage.GetPixel(11, 8).A <= 0.1f ||
            _currentRoom.GetTerrainInfo(cube.Position).Collision != 0x0f,
            "Room 4:20 did not create its source-ordered cube/flame/sensor set " +
            "with PALH_89's initial blue/yellow cube sprite " +
            $"(orientation={cube.Orientation}, position={cube.Position}, " +
            $"flames={_entities.Entities<ColoredCubeFlameRoomEntity>().Count}, " +
            $"sensors={_entities.Entities<ColoredCubeSensorRoomEntity>().Count}, " +
            $"colors={string.Join(',', cubeColors.Select(color => $"{color:x8}"))}).");
        _sound.ClearPlayRequestAudit();
        for (int push = 0; push < 3; push++)
        {
            Vector2 oldPosition = cube.Position;
            Vector2 approachPosition = oldPosition + Vector2.Down * 14;
            for (int approach = 0; approach < 8; approach++)
            {
                Vector2 movement = _playerWorld.ResolveMovement(
                    approachPosition, Vector2.Up, allowWallSlide: true);
                if (movement == Vector2.Zero)
                    break;
                approachPosition += movement;
            }
            _player.WarpTo(approachPosition);
            _player.Face(Vector2I.Up);
            UpdatePushingStateForValidation(_player,Vector2.Up);
            FailIf(
                _player.Position != oldPosition + Vector2.Down * 10 ||
                !_player.IsPushing,
                "Room 4:20 normal movement did not stop Link at the source " +
                "cube-collision boundary and select his wall-push animation " +
                $"(position={_player.Position}, cube={oldPosition}, " +
                $"pushing={_player.IsPushing}, " +
                $"top-left-solid={_currentRoom.IsSolid(_player.Position + new Vector2(-3, -3))}, " +
                $"top-right-solid={_currentRoom.IsSolid(_player.Position + new Vector2(2, -3))}, " +
                $"entity-blocked={_entities.BlocksLink(_player.Position)}).");
            StepEntities(20);
            FailIf(
                _currentRoom.GetTerrainInfo(oldPosition).Collision != 0x00,
                "Room 4:20 cube did not clear its old collision cell while rolling.");
            for (int frame = 0; frame < 100 && cube.Moving; frame++)
                StepEntities();
            FailIf(
                cube.Moving || cube.Position != oldPosition + Vector2.Up * 16,
                $"Room 4:20 cube did not complete upward roll {push + 1}.");
            FailIf(
                _currentRoom.GetTerrainInfo(cube.Position).Collision != 0x0f,
                "Room 4:20 cube did not restore collision at its centered endpoint.");
        }
        UpdatePushingStateForValidation(_player,Vector2.Zero);
        StepEntities();
        FailIf(
            cube.Position != new Vector2(0xa8, 0x48) || cube.Orientation != 4 ||
            _entities.ActiveTriggers != 0x01 ||
            _entities.Entities<ColoredCubeFlameRoomEntity>().Any(flame => !flame.Visible) ||
            _entities.Entities<ColoredCubeFlameRoomEntity>().Any(flame => flame.Palette != 2) ||
            _sound.PlayRequestsFor(SoundId.SndMoveBlock2) != 3 ||
            _sound.PlayRequestsFor(SoundId.SndLightTorch) != 1,
            "Room 4:20 cube did not solve at $4a with color $82 and four matching flames.");

        // leaving clears wRotatingCubeColor with the room session. The new
        // flame objects must observe the reinitialized cube before their first
        // drawable frame, not after their first fixed update.
        PrepareRoom(0x1f);
        PrepareRoom(0x20);
        ColoredCubeRoomEntity reenteredCube =
            _entities.Entities<ColoredCubeRoomEntity>().Single();
        FailIf(
            reenteredCube.Position != new Vector2(0xa8, 0x78) ||
            _entities.Entities<ColoredCubeFlameRoomEntity>().Any(flame => flame.Visible),
            "Room 4:20 re-entry exposed solved colored flames before the first entity update.");



        // native state zero publishes force0b during scrolling preload. The
        // first normal Link visit consumes it; the following state0b visit
        // initializes/decrements/moves through the source $16-update counter.
        _saveData.SetRoomFlag(4, 0x18, OracleSaveData.RoomFlag80, false);
        PrepareRoom(0x17);
        _player.WarpTo(new Vector2(_currentRoom.Width - 6, 0x58));
        _transitions.BeginValidationScroll(_player, Vector2I.Right, 0x18);
        StepGameplayUpdates(1, Vector2.Zero);
        OracleRoomData scrollingMinibossRoom = _world.LoadRoom(4, 0x18);
        FailIf(_runtimeState.ReadField("wLinkForceState") != 0x0b ||
            _runtimeState.ReadField("wLinkStateParameter") != 0x16 ||
            _player.FacingVector != Vector2I.Right || _entities.Entities<GiantGhiniChild>().Count != 3,
            "Room4:18 state-zero preload must publish native force0b/parameter16, direction and its three children before scrolling ends.");
        _transitions.UpdateScroll(1.0);
        Vector2 minibossEntry = _player.Position;
        void StepEntry(int count = 1) => StepGameplayUpdates(count,Vector2.Zero,[],[],batched:true);
        StepEntry();
        FailIf(_player.Position != minibossEntry, "Room 4:18 moved Link on the boss initialization update.");
        StepEntry();
        FailIf(
            _player.Position != minibossEntry + Vector2.Right || !_player.Walking,
            "Room 4:18 did not initialize LINK_STATE_FORCE_MOVEMENT one " +
            "update after consuming the preloaded request.");
        StepEntry(20);
        FailIf(
            _player.Position != minibossEntry + Vector2.Right * 21.0f,
            $"Room 4:18 forced Link to {_player.Position} instead of 21 " +
            $"pixels inward from {minibossEntry}.");
        StepEntry();
        Vector2 leftShutter = new(0x08, 0x58);
        FailIf(
            _player.Position != minibossEntry + Vector2.Right * 21.0f ||
            _player.Walking,
            "Room 4:18 did not finish the $16 forced-entry counter after " +
            "Link cleared the left miniboss shutter.");
        for (int i = 0; !scrollingMinibossRoom.IsSolid(leftShutter) && i < 8; i++) StepEntry();
        FailIf(!scrollingMinibossRoom.IsSolid(leftShutter) || _player.Position != minibossEntry + Vector2.Right * 21.0f,
            "Room4:18 must finish its delayed shutter script without extending Link's forced walk.");

        _saveData.SetRoomFlag(4, 0x18, OracleSaveData.RoomFlag80, false);
        _sound.ClearPlayRequestAudit();
        PrepareRoom(0x18);
        GiantGhiniBoss giant = _entities.Entities<GiantGhiniBoss>().Single();
        StepEntities();
        ulong giantVisualHash = OracleGraphicsCache.PixelHash(
            giant.CurrentAnimationTexture.GetImage());
        ulong childVisualHash = OracleGraphicsCache.PixelHash(
            _entities.Entities<GiantGhiniChild>().First()
                .CurrentAnimationTexture.GetImage());
        FailIf(
            giantVisualHash != 0xc57b0cfc29363e48UL ||
            // enemyCode3f state zero loads frame zero; its waiting state
            // does not call enemyAnimate. Do not skip to the second frame.
            _entities.Entities<GiantGhiniChild>().First().Animation.FrameIndex != 0 ||
            childVisualHash != 0xc2b3f5a450ab7ce4UL,
            $"Giant Ghini (${giantVisualHash:x16}) or its children (${childVisualHash:x16}) did not compose the imported " +
            "black-on-white sprite chain with white color-0 transparency.");
        FailIf(
            giant.ChildrenAlive != 3 ||
            _entities.Entities<GiantGhiniChild>().Count != 3,
            "Room 4:18 did not spawn Giant Ghini's three linked children.");
        StepEntities(181);
        BossShadowEffect giantShadow =
            _entities.Entities<BossShadowEffect>().Single();
        FailIf(
            _sound.PlayRequestsFor(SoundId.SndCtrlStopMusic) != 1 ||
            _sound.PlayRequestsFor(SoundId.MusMiniboss) != 1 ||
            giantShadow.Size != 1 || giantShadow.YOffset != 12 ||
            giantShadow.Position != giant.Position + Vector2.Down * 12 ||
            giantShadow.AnimationIndex != 2 ||
            BossShadowEffect.AnimationIndexFor(0, -1) != 1 ||
            BossShadowEffect.AnimationIndexFor(0, -33) != 1 ||
            BossShadowEffect.AnimationIndexFor(0, -65) != 0 ||
            BossShadowEffect.AnimationIndexFor(0, -97) != 0 ||
            BossShadowEffect.AnimationIndexFor(1, -1) != 2 ||
            BossShadowEffect.AnimationIndexFor(1, -33) != 1 ||
            BossShadowEffect.AnimationIndexFor(1, -65) != 1 ||
            BossShadowEffect.AnimationIndexFor(1, -97) != 0 ||
            BossShadowEffect.AnimationIndexFor(2, -1) != 3 ||
            BossShadowEffect.AnimationIndexFor(2, -33) != 2 ||
            BossShadowEffect.AnimationIndexFor(2, -65) != 1 ||
            BossShadowEffect.AnimationIndexFor(2, -97) != 0,
            "Giant Ghini did not stop dungeon music for its intro and begin " +
            "miniboss music with its source PART_SHADOW after state 0, " +
            "shutter completion, and the 120/60-update entrance.");
        var respawnPuffSpawns = new List<RoomEntitySpawn>();
        var respawnedChild = new GiantGhiniChild();
        respawnedChild.Initialize(
            _entities.Entities<GiantGhiniChild>().First().Record,
            giant,
            _currentRoom,
            0, _random);
        respawnedChild.UpdateFrame(
            _player, anyButtonJustPressed: false, frameCounter: 0,
            respawnPuffSpawns);
        FailIf(
            respawnPuffSpawns is not
            [PuzzlePuffSpawn { Sound: SoundId.SndPoof }],
            "A respawned Giant Ghini child did not create the source " +
            "INTERAC_PUFF/SND_POOF appearance effect.");
        respawnedChild.Free();
        Vector2 beforeCharge=giant.Position;
        giant.ChildAttached(_player);
        FailIf(giant.State!=GiantGhiniBossBossState.Moving,
            "A Giant Ghini child request must wait for the parent's own next handler.");
        StepEntities();
        FailIf(giant.State!=GiantGhiniBossBossState.Charging||giant.Position!=beforeCharge||
            giant.Animation.FrameIndex!=0||SomariaPrivate<int>(giant.Animation,"_frameCounter")!=7,
            "Giant Ghini charge entry must set animation1 without planar motion or consuming its first seven-update animation hold.");
        StepEntities(6);
        FailIf(giant.Animation.FrameIndex!=0||SomariaPrivate<int>(giant.Animation,"_frameCounter")!=1,
            "enemyAnimation377f0 must retain frame0 through six subsequent charging updates.");
        StepEntities();
        ulong chargingVisualHash = OracleGraphicsCache.PixelHash(
            giant.CurrentAnimationTexture.GetImage());
        giant.ChildDetached();
        FailIf(
            chargingVisualHash != 0x170a29eaf8025ffcUL,
            $"Giant Ghini's charge animation did not reach the corrected second block: hash${chargingVisualHash:x16}, state{giant.State}, animation{giant.AnimationIndex}/{giant.Animation.FrameIndex}, clock{SomariaPrivate<int>(giant.Animation,"_frameCounter")}, XY{giant.Position}, Link{_player.Position}.");
        int giantHealth = giant.Health;
        _sound.ClearPlayRequestAudit();
        _player.WarpTo(giant.Position + Vector2.Down * 12.0f);
        _player.Face(Vector2I.Up);
        _player.StartSwordAttackForValidation(Vector2.Up);
        for (int visit = 0; visit < 17 && giant.Health == giantHealth; visit++)
        {
            _player.AdvanceSwordForValidation(1, buttonHeld: false);
            StepEntities();
            _entities.ResolvePostObjectCollisions(_player);
        }
        FailIf(
            giant.Health >= giantHealth ||
            _sound.PlayRequestsFor(SoundId.SndBossDamage) != 1,
            "Giant Ghini did not accept Link's real upward sword swing with " +
            "the source boss-damage response.");
        int giantHealthAfterHit = giant.Health;
        FailIf(
            giant.TakeSwordHit(giant.Position, damage: 20) ||
            giant.Health != giantHealthAfterHit,
            "Giant Ghini accepted a second hit during boss invincibility.");
        StepEntities(31);
        FailIf(
            giant.TakeSwordHit(giant.Position, damage: 20) ||
            giant.Health != giantHealthAfterHit,
            "Giant Ghini's source 32-update invincibility ended early.");
        StepEntities();
        _sound.ClearPlayRequestAudit();
        int childrenAtBossDeath =
            _entities.Entities<GiantGhiniChild>().Count;
        int giantDeathEvents = 0;
        void RecordGiantDeath() => giantDeathEvents++;
        _entities.EnemyDefeated += RecordGiantDeath;
        var giantAdapter = _entities.EntityAdapters<GiantGhiniBossRoomEntity>().Single();
        FailIf(!giantAdapter.ApplyMeleeItemCollision(ItemCollisionType.L1Sword, giant.CollisionBounds,
            giant.Position, 20, new List<RoomEntitySpawn>()), "Giant Ghini rejected the source lethal boss hit.");
        FailIf(
            !giant.Defeated ||
            !giant.DrawEnabled ||
            !giant.NativeHitPending ||
            _sound.PlayRequestsFor(SoundId.SndBossDamage) != 1 ||
            _sound.PlayRequestsFor(SoundId.SndBossDead) != 0,
            "Giant Ghini must publish the lethal hit before the shared boss-death dispatch.");
        StepEntities();
        FailIf(
            _entities.Entities<EnemyDeathPuffEffect>().Count != childrenAtBossDeath ||
            _entities.Entities<StationaryDebrisEffect>().Count != 0 ||
            _entities.Entities<KillEnemyPuffEffect>().Count != 0 ||
            giantDeathEvents != childrenAtBossDeath ||
            _sound.PlayRequestsFor(SoundId.SndKillEnemy) !=
                childrenAtBossDeath,
            "Giant Ghini's parent-death cleanup did not route every live " +
            "child through the ordinary enemy death puff " +
            $"(before={childrenAtBossDeath}, " +
            $"children={_entities.Entities<GiantGhiniChild>().Count}, " +
            $"death={_entities.Entities<EnemyDeathPuffEffect>().Count}, " +
            $"puzzle={_entities.Entities<StationaryDebrisEffect>().Count}, " +
            $"kill={_entities.Entities<KillEnemyPuffEffect>().Count}, " +
            $"sounds={_sound.PlayRequestsFor(SoundId.SndKillEnemy)}).");
        StepEntities();
        FailIf(!_entities.LinkCollisionsAndMenuDisabled || !_entities.PlayerMenusDisabled ||
            giant.NativeCounter1 != 119 || _sound.PlayRequestsFor(SoundId.SndBossDead) != 1,
            "Giant Ghini must start common boss death on NO_HEALTH, not JUST_HIT.");
        StepEntities(119);
        BossDeathExplosionEffect giantExplosion =
            _entities.Entities<BossDeathExplosionEffect>().Single();
        FailIf(
            _entities.Entities<GiantGhiniBoss>().Count != 0 ||
            _entities.Entities<GiantGhiniChild>().Count != 0 ||
            _entities.Entities<BossShadowEffect>().Count != 0 ||
            _entities.Entities<EnemyDeathPuffEffect>().Count != 0 ||
            giantDeathEvents != childrenAtBossDeath ||
            giantExplosion.BossId != 0x70 || giantExplosion.AnimationDuration != 78 ||
            giantExplosion.CurrentTextureSize != new Vector2(48, 48) ||
            giantExplosion.CurrentDrawOffset != new Vector2(-24, -24) ||
            _saveData.HasRoomFlag(4, 0x18, OracleSaveData.RoomFlag80) ||
            _entities.Entities<MinibossPortal>().Count != 0 ||
            !_entities.LinkCollisionsAndMenuDisabled ||
            _sound.PlayRequestsFor(SoundId.SndBigExplosion) != 1 ||
            _sound.PlayRequestsFor(SoundId.MusSpiritsGrave) != 1 ||
            _sound.ActiveMusic != SoundId.MusSpiritsGrave,
            "Giant Ghini did not enter the source 78-update, enemy-counting " +
            "boss explosion without a boss kill-counter event and with the " +
            "complete 48x48 source OAM before its reward wait.");
        _entities.EnemyDefeated -= RecordGiantDeath;
        StepEntities(78);
        FailIf(
            _entities.Entities<BossDeathExplosionEffect>().Count != 1 ||
            _saveData.HasRoomFlag(4, 0x18, OracleSaveData.RoomFlag80),
            "Giant Ghini's terminal boss-explosion frame did not retain the " +
            "enemy count for its complete source duration.");
        int giantDropRandomCalls = _entities.RandomCalls;
        StepEntities();
        FailIf(
            _entities.Entities<BossDeathExplosionEffect>().Count != 0 ||
            _saveData.HasRoomFlag(4, 0x18, OracleSaveData.RoomFlag80) ||
            _entities.Entities<ItemDropEffect>() is not
                [{ SubId: ItemDropDatabase.Fairy, ElapsedFrames: 0 }] ||
            _entities.RandomCalls != giantDropRandomCalls + 2,
            "Giant Ghini's boss explosion did not release its enemy count on " +
            "the update after the terminal frame and resolve enemy record `$70 " +
            "to its guaranteed ITEM_DROP_FAIRY.");
        StepEntities();
        FailIf(
            !_saveData.HasRoomFlag(4, 0x18, OracleSaveData.RoomFlag80) ||
            _entities.Entities<MinibossPortal>().Count != 0 ||
            _entities.Entities<ItemDropEffect>() is not
                [{ SubId: ItemDropDatabase.Fairy, ElapsedFrames: 1,
                    State: DropState.Bouncing }] ||
            _entities.RandomCalls != giantDropRandomCalls + 5,
            "Room 4:18 did not begin its reward wait while the spawned fairy " +
            "initialized from three shared global RNG values.");
        StepEntities(); // wait20 starts after the flag-publication yield.
        StepEntities(19);
        FailIf(
            _entities.Entities<MinibossPortal>().Count != 0,
            "Room 4:18 created its portal before the native 20-update reward wait.");
        StepEntities();
        FailIf(
            _entities.Entities<MinibossPortal>().Count != 1 ||
            !_entities.LinkCollisionsAndMenuDisabled,
            "Room $4:$18 must create its portal after wait20 and yield before enabling Link.");
        StepEntities();
        FailIf(_entities.LinkCollisionsAndMenuDisabled || _entities.PlayerMenusDisabled,
            "Room $4:$18 must enable Link on the script update after portal allocation.");

        _sound.ClearPlayRequestAudit();
        PrepareRoom(0x18);
        Vector2 upperMinibossShutter = new(0x78, 0x08);
        FailIf(
            _entities.Entities<GiantGhiniBoss>().Count != 0 ||
            _entities.Entities<GiantGhiniChild>().Count != 0 ||
            !_currentRoom.IsSolid(upperMinibossShutter) ||
            !_currentRoom.IsSolid(leftShutter),
            "Completed room 4:18 did not begin re-entry with its source " +
            "boss stream suppressed and both layout shutters closed.");
        StepEntities(4); // radii, angle, empty-enemy branch, setstate2.
        StepEntities();
        StepEntities(5);
        FailIf(
            !_currentRoom.IsSolid(upperMinibossShutter) ||
            !_currentRoom.IsSolid(leftShutter),
            "Completed room 4:18 opened its shutters before the source " +
            "six-update interleaved animation elapsed.");
        StepEntities();
        FailIf(
            _currentRoom.IsSolid(upperMinibossShutter) ||
            _currentRoom.IsSolid(leftShutter),
            "Completed room 4:18 did not reopen both zero-enemy shutters " +
            "with the source interleaved animation " +
            $"(upSolid={_currentRoom.IsSolid(upperMinibossShutter)}, " +
            $"leftSolid={_currentRoom.IsSolid(leftShutter)}).");

        _saveData.SetRoomFlag(4, 0x13, OracleSaveData.RoomFlag80, false);
        _saveData.SetRoomFlag(4, 0x13, OracleSaveData.RoomFlagItem, false);
        _sound.ClearPlayRequestAudit();
        // keep this independent boss encounter reproducible when unrelated
        // ordinary-enemy checks above gain source-required RNG calls.
        RestoreOracleRandomForValidation(encounterRandom);
        // The carried head now uses the real reserved item phase and the
        // normal held-position tail/post-object collision dispatcher.
        void StepPumpkinEntities(int count = 1)
        {
            for (int visit = 0; visit < count; visit++)
            {
                StepEntities();
                _entities.UpdateHeldObjectPosition(_player);
                _entities.ResolvePostObjectCollisions(_player);
            }
        }
        PrepareRoom(0x13);
        int pumpkinInitializationRandomCalls = _entities.RandomCalls;
        StepPumpkinEntities();
        FailIf(_entities.RandomCalls != pumpkinInitializationRandomCalls + 1,
            "Pumpkin Head state0 must consume its common enemy initialization RNG draw before the landing trace.");
        for (int visit = 0; visit < 240 && (_entities.Entities<PumpkinHeadBoss>().Count == 0 ||
            _entities.Entities<PumpkinHeadBoss>().Single().InitializationPending ||
            _entities.EntityAdapters<PumpkinHeadFollowerRoomEntity>().Any(f => f.UpdatesDuringDialogue)); visit++)
            StepPumpkinEntities();
        PumpkinHeadBoss pumpkin = _entities.Entities<PumpkinHeadBoss>().Single();
        FailIf(_entities.EntityAdapters<PumpkinHeadFollowerRoomEntity>().Count() != 2 ||
            _entities.RandomCalls != pumpkinInitializationRandomCalls + 4,
            "Pumpkin Head spawner must allocate body/ghost/head and consume each native state-zero RNG draw.");
        int pumpkinImpactRandomCalls = _entities.RandomCalls;
        bool observedInitialPumpkinShake = false;
        int expectedHeadPriority = pumpkin.HeadDrawPriority;
        for (int frame = 0; frame < 240 && pumpkin.IntroActive; frame++)
        {
            // Source head state0a computes relative priority before copying
            // its body's position and replacing zh. Capture the old head
            // position for the final intro-to-follower visit.
            expectedHeadPriority = ObjectDrawPriority.RelativeToLink(
                pumpkin.HeadPosition.Y, _player.NativeObjectPriorityY, pumpkin.HeadZ);
            StepPumpkinEntities();
            if (!observedInitialPumpkinShake && _entities.ScreenShakeCounter > 0)
            {
                observedInitialPumpkinShake = true;
                FailIf(
                    _entities.ScreenShakeCounter != 29 ||
                    _entities.RandomCalls != pumpkinImpactRandomCalls + 2,
                    "Pumpkin Head's first landing did not begin the source " +
                    "30-update shake with Y/X RNG consumption on its impact update.");
            }
        }
        BossShadowEffect pumpkinShadow =
            _entities.Entities<BossShadowEffect>().Single();
        FailIf(
            pumpkin.IntroActive ||
            !observedInitialPumpkinShake ||
            _sound.PlayRequestsFor(SoundId.SndCtrlStopMusic) != 1 ||
            _sound.PlayRequestsFor(SoundId.SndDoorClose) != 1 ||
            _sound.PlayRequestsFor(SoundId.MusBoss) != 1 ||
            pumpkin.BodyPalette != 1 ||
            pumpkin.GhostPalette != 5 ||
            pumpkin.HeadPalette != 3 ||
            pumpkin.BodyDrawPriority != 8 || pumpkin.GhostDrawPriority != 8 || pumpkin.HeadDrawPriority != expectedHeadPriority ||
            pumpkinShadow.Size != 1 || pumpkinShadow.YOffset != 6 ||
            pumpkinShadow.Position != pumpkin.Position + Vector2.Down * 6 ||
            pumpkinShadow.Visible,
            "Pumpkin Head did not complete its three-height ceiling fall, " +
            "impact delay, source body/ghost/head palettes, and boss-music handoff.");
        for (int frame = 0; frame < 2400 &&
             _entities.Entities<PumpkinHeadProjectile>().Count == 0;
             frame++)
        {
            _player.WarpTo(
                pumpkin.Position +
                OracleObjectMovement.Shared.Direction(pumpkin.Angle) * 32.0f);
            StepPumpkinEntities();
        }
        // ENEMY firing precedes PART$42 state0, so the checked primary and
        // its later-slot siblings initialize in this same object update.
        FailIf(_entities.Entities<PumpkinHeadProjectile>().Count != 3,
            "Pumpkin Head's native birth update must initialize its three-way PART$42 fan.");
        List<PumpkinHeadProjectile> pumpkinShots =
            _entities.Entities<PumpkinHeadProjectile>();
        Vector2 mouthOffset = pumpkin.Angle switch
        {
            ObjectAngle.Up => new Vector2(0, -4),
            ObjectAngle.Right => new Vector2(4, 2),
            ObjectAngle.Down => new Vector2(0, 4),
            _ => new Vector2(-4, 2)
        };
        Vector2 expectedShotPosition =
            pumpkin.HeadPosition + new Vector2(0, pumpkin.HeadZ) + mouthOffset;
        var expectedShotAngles = new HashSet<int>
        {
            (pumpkin.Angle - 2) & 0x1f,
            pumpkin.Angle,
            (pumpkin.Angle + 2) & 0x1f
        };
        FailIf(
            pumpkinShots.Count != 3 ||
            pumpkinShots.Any(shot => shot.Position != expectedShotPosition || shot.Delay != 8) ||
            pumpkinShots.Any(shot => shot.CollisionBounds.Size != new Vector2(4, 8)) ||
            !expectedShotAngles.SetEquals(pumpkinShots.Select(shot => shot.Angle)),
            "Pumpkin Head did not create its delayed three-way projectile spread " +
            "from the source cardinal mouth offset " +
            $"(boss angle=${pumpkin.Angle:x2}, expected={expectedShotPosition}, " +
            $"shots={string.Join("; ", pumpkinShots.Select(shot =>
                $"{shot.Position}/${shot.Angle:x2}/d{shot.Delay}"))}).");
        int pumpkinHealth = pumpkin.BodyHealth;
        _sound.ClearPlayRequestAudit();
        _player.WarpTo(pumpkin.Position + Vector2.Down * 12.0f);
        _player.Face(Vector2I.Up);
        _player.StartSwordAttackForValidation(Vector2.Up);
        for (int visit = 0; visit < 17 && pumpkin.BodyHealth == pumpkinHealth; visit++)
        {
            _player.AdvanceSwordForValidation(1, buttonHeld: false);
            StepPumpkinEntities();
        }
        FailIf(
            pumpkin.BodyHealth >= pumpkinHealth ||
            _sound.PlayRequestsFor(SoundId.SndBossDamage) != 1,
            "Pumpkin Head's body did not accept Link's real upward sword swing " +
            "with the source boss-damage response.");
        int pumpkinHealthAfterHit = pumpkin.BodyHealth;
        FailIf(
            pumpkin.ApplySwordHit(
                pumpkin.CollisionBounds, pumpkin.Position, damage: 20) ||
            pumpkin.BodyHealth != pumpkinHealthAfterHit,
            "Pumpkin Head accepted a second hit during boss invincibility.");
        StepPumpkinEntities(31);
        FailIf(
            pumpkin.ApplySwordHit(
                pumpkin.CollisionBounds, pumpkin.Position, damage: 20) ||
            pumpkin.BodyHealth != pumpkinHealthAfterHit,
            "Pumpkin Head's source 32-update invincibility ended early.");
        StepPumpkinEntities();
        var bodyDestructionSpawns = new List<RoomEntitySpawn>();
        var existingBodyPuffs = _entities.Entities<StationaryDebrisEffect>().ToHashSet();
        pumpkin.ApplySwordHit(pumpkin.CollisionBounds, pumpkin.Position, damage: 20, bodyDestructionSpawns);
        FailIf(pumpkin.BodyHealth != 0 || !pumpkin.BodyHitPending || pumpkin.State == BossState.HeadExposed || bodyDestructionSpawns.Count != 0,
            "Lethal collision must publish JUST_HIT without allocating the puff.");
        StepPumpkinEntities();
        FailIf(pumpkin.BodyHealth != 0 || pumpkin.BodyHitPending || pumpkin.State == BossState.HeadExposed ||
            _entities.Entities<StationaryDebrisEffect>().Any(effect => !existingBodyPuffs.Contains(effect)),
            "Pumpkin Head must execute its JUST_HIT visit before NO_HEALTH.");
        StepPumpkinEntities();
        FailIf(pumpkin.State != BossState.HeadExposed || pumpkin.BodyHealth != 8 ||
            !_entities.Entities<StationaryDebrisEffect>().Any(effect => !existingBodyPuffs.Contains(effect)),
            "The next admitted NO_HEALTH visit must expose the head and allocate the original puff.");
        // the head and ghost first launch with speed -$120 and separate
        // gravities. The head only joins the grabbable buffer after landing.
        for (int frame = 0; frame < 60 && pumpkin.HeadZ < 0; frame++)
            StepPumpkinEntities();
        FailIf(pumpkin.HeadZ != 0, "Pumpkin Head's severed head did not finish its source airborne arc.");
        StepPumpkinEntities(); // state12 publishes its native grabbable slot on the following visit.
        // $0d keeps the lifted head on the ghost's source six-pixel-radius
        // collision path once the straight-up throw reaches matching Z.
        _player.WarpTo(pumpkin.HeadPosition + Vector2.Down * 13);
        _player.Face(Vector2I.Up);
        _sound.ClearPlayRequestAudit();
        FailIf(
            !_playerWorld.TryUseBracelet(_player, primaryButton: false) ||
            !pumpkin.HeadHeld || pumpkin.HeadDrawPriority != 11 ||
            _bracelet.State != BraceletState.LiftingEntity,
            "Pumpkin Head's exposed head did not enter the shared Bracelet lift parent.");
        for (int frame = 0; frame < 12; frame++)
        {
            FailIf(
                !_playerWorld.UpdateBracelet(
                _player, Vector2.Zero,
                primaryHeld: false, secondaryHeld: false,
                itemButtonJustPressed: false),
                "Pumpkin Head's shared Bracelet lift released Link before its 13-update boundary.");
            StepPumpkinEntities();
        }
        FailIf(
            _playerWorld.UpdateBracelet(
                _player, Vector2.Zero,
                primaryHeld: false, secondaryHeld: false,
                itemButtonJustPressed: false) ||
            _bracelet.State != BraceletState.HoldingEntity ||
            !_player.IsCarryingObject ||
            _sound.PlayRequestsFor(SoundId.SndPickup) != 1,
            "Pumpkin Head's shared Bracelet lift did not finish with its carried pose and SND_PICKUP.");
        StepPumpkinEntities();

        // send the first head across the room. The exposed ghost's $5e
        // collision row accepts a normal sword strike independently of the
        // thrown-head collision, so this cycle validates the ordinary sword
        // path without accidentally killing the ghost with its head.
        _player.Face(Vector2I.Right);
        StepPumpkinEntities();

        // state 3 accepts either newly pressed item button. The native entity
        // owns its body flight while the shared parent retains Link's throw.
        FailIf(
            !_playerWorld.UpdateBracelet(
                _player, Vector2.Right,
                primaryHeld: true, secondaryHeld: false,
                itemButtonJustPressed: true) ||
            pumpkin.HeadHeld ||
            !_entities.ReservedBraceletChildActive ||
            pumpkin.HeadThrowDirection != Vector2I.Right ||
            _bracelet.State != BraceletState.Throwing ||
            _sound.PlayRequestsFor(SoundId.SndThrow) != 1,
            "Pumpkin Head's held head did not use the shared either-button Bracelet throw.");
        StepPumpkinEntities();
        for (int frame = 0; frame < 120 && pumpkin.HeadThrown; frame++)
        {
            if (_bracelet.State == BraceletState.Throwing)
            {
                _playerWorld.UpdateBracelet(
                    _player, Vector2.Zero,
                    primaryHeld: false, secondaryHeld: false,
                    itemButtonJustPressed: false);
            }
            StepPumpkinEntities();
        }
        FailIf(
            pumpkin.HeadThrown ||
            _entities.ReservedBraceletChildActive ||
            _bracelet.State != BraceletState.Idle ||
            pumpkin.GhostHealth != 8,
            "Pumpkin Head's source weight-zero Bracelet throw did not land " +
            "clear of the fleeing ghost " +
            $"(head={pumpkin.HeadPosition}, z={pumpkin.HeadZ}, " +
            $"thrown={pumpkin.HeadThrown}, ghost={pumpkin.GhostPosition}, " +
            $"ghostHealth={pumpkin.GhostHealth}, state={pumpkin.State}).");

        Vector2 firstHeadLandingPosition = pumpkin.HeadPosition;
        _sound.ClearPlayRequestAudit();
        _player.WarpTo(pumpkin.GhostPosition + Vector2.Down * 12);
        _player.Face(Vector2I.Up);
        _player.StartSwordAttackForValidation(Vector2.Up);
        for (int visit = 0; visit < 17 && pumpkin.GhostHealth == 8; visit++)
        {
            _player.AdvanceSwordForValidation(1, buttonHeld: false);
            StepPumpkinEntities();
        }
        FailIf(
            pumpkin.GhostHealth != 6 ||
            pumpkin.State != BossState.HeadExposed ||
            _sound.PlayRequestsFor(SoundId.SndBossDamage) != 1,
            "Pumpkin Head's exposed $5e ghost did not accept Link's normal " +
            "level-one sword damage with its source hit response " +
            $"(health={pumpkin.GhostHealth}, state={pumpkin.State}).");
        FailIf(
            pumpkin.ApplySwordHit(
                pumpkin.CollisionBounds, pumpkin.GhostPosition, damage: 2) ||
            pumpkin.GhostHealth != 6,
            "Pumpkin Head's exposed ghost accepted another hit during its " +
            "source 32-update invincibility.");

        for (int frame = 0; frame < 360 &&
             pumpkin.State != BossState.Active;
             frame++)
        {
            StepPumpkinEntities();
        }
        FailIf(
            pumpkin.State != BossState.Active ||
            pumpkin.Position != firstHeadLandingPosition ||
            pumpkin.GhostHealth != 6 ||
            _sound.PlayRequestsFor(SoundId.SndPoof) != 1 ||
            _sound.PlayRequestsFor(SoundId.SndKillEnemy) != 0,
            "Pumpkin Head did not regenerate its full body at the landed " +
            "head's copied position with INTERAC_PUFF/SND_POOF while " +
            "preserving ghost health " +
            $"(body={pumpkin.Position}, head={firstHeadLandingPosition}, " +
            $"ghostHealth={pumpkin.GhostHealth}, state={pumpkin.State}).");

        // the ghost owns eight persistent health points. A thrown weight-zero
        // head uses ITEM_BRACELET's three damage, so two more exposure cycles
        // are required after the level-one sword hit above.
        for (int expectedHealth = 3; expectedHealth >= 0; expectedHealth -= 3)
        {
            FailIf(
                !pumpkin.ApplySwordHit(
                    pumpkin.CollisionBounds, pumpkin.Position, damage: 20) ||
                pumpkin.BodyHealth != 0,
                "Pumpkin Head's regenerated body did not enter another " +
                "head-exposure cycle.");
            StepPumpkinEntities(2);
            FailIf(pumpkin.State != BossState.HeadExposed, "Pumpkin Head must dispatch NO_HEALTH after its JUST_HIT visit.");
            for (int frame = 0; frame < 60 && pumpkin.HeadZ < 0; frame++)
                StepPumpkinEntities();
            FailIf(
                pumpkin.HeadZ != 0,
                "Pumpkin Head's head did not become grabbable on a later " +
                "exposure cycle.");
            StepPumpkinEntities();

            _player.WarpTo(pumpkin.HeadPosition + Vector2.Down * 13);
            _player.Face(Vector2I.Up);
            FailIf(
                !_playerWorld.TryUseBracelet(_player, primaryButton: false),
                "Pumpkin Head's head could not be lifted on a later " +
                "exposure cycle.");
            for (int frame = 0; frame < 13; frame++)
            {
                _playerWorld.UpdateBracelet(
                    _player, Vector2.Zero,
                    primaryHeld: false, secondaryHeld: false,
                    itemButtonJustPressed: false);
                StepPumpkinEntities();
            }
            StepPumpkinEntities();
            FailIf(
                !_playerWorld.UpdateBracelet(
                    _player, Vector2.Up,
                    primaryHeld: true, secondaryHeld: false,
                    itemButtonJustPressed: true) ||
                pumpkin.HeadThrowDirection != Vector2I.Up,
                "Pumpkin Head's head could not be thrown on a later " +
                "exposure cycle.");

            for (int frame = 0; frame < 240 &&
                 pumpkin.GhostHealth > expectedHealth &&
                 pumpkin.State != BossState.Dying;
                 frame++)
            {
                if (_bracelet.State == BraceletState.Throwing)
                {
                    _playerWorld.UpdateBracelet(
                        _player, Vector2.Zero,
                        primaryHeld: false, secondaryHeld: false,
                        itemButtonJustPressed: false);
                }
                StepPumpkinEntities();
            }
            FailIf(
                pumpkin.GhostHealth != expectedHealth,
                "Pumpkin Head's thrown head did not apply ITEM_BRACELET's " +
                "source three damage to the exposed ghost " +
                $"(expected={expectedHealth}, actual={pumpkin.GhostHealth}, " +
                $"head={pumpkin.HeadPosition}, ghost={pumpkin.GhostPosition}).");
            if (expectedHealth > 0)
            {
                for (int frame = 0; frame < 360 &&
                     pumpkin.State != BossState.Active;
                     frame++)
                {
                    if (_bracelet.State == BraceletState.Throwing)
                    {
                        _playerWorld.UpdateBracelet(
                            _player, Vector2.Zero,
                            primaryHeld: false, secondaryHeld: false,
                            itemButtonJustPressed: false);
                    }
                    StepPumpkinEntities();
                }
                FailIf(
                    pumpkin.State != BossState.Active,
                    "Pumpkin Head did not regenerate after a nonlethal " +
                    "thrown-head hit.");
            }
        }
        FailIf(pumpkin.GhostHealth != 0 || !pumpkin.GhostHitPending || pumpkin.State != BossState.HeadExposed,
            "The lethal ghost collision must publish JUST_HIT before death dispatch.");
        StepPumpkinEntities();
        FailIf(pumpkin.GhostHitPending || pumpkin.State != BossState.HeadExposed,
            "The ghost must execute its JUST_HIT visit before NO_HEALTH.");
        StepPumpkinEntities();
        FailIf(pumpkin.State != BossState.Dying || pumpkin.GhostDeathCounter != 119 ||
            pumpkin.BodyRetired || pumpkin.HeadRetired || !pumpkin.ShadowOwnerExists,
            "First NO_HEALTH must start the native 120-visit death wait with related slots intact.");
        FailIf(
            !_entities.LinkCollisionsAndMenuDisabled ||
            !_entities.PlayerMenusDisabled,
            "Pumpkin Head's common boss-death path did not disable Link collisions and menus.");
        int pumpkinDeathEvents = 0;
        void RecordPumpkinDeath() => pumpkinDeathEvents++;
        _entities.EnemyDefeated += RecordPumpkinDeath;
        StepPumpkinEntities();
        FailIf(!pumpkin.HeadRetired || pumpkin.BodyRetired || pumpkin.BodyHealth != 0 ||
            !pumpkin.ShadowOwnerExists || pumpkin.GhostDeathCounter != 118,
            "The next ghost visit kills the links; only the later physical head slot retires this update.");
        StepPumpkinEntities();
        FailIf(!pumpkin.BodyRetired || pumpkin.ShadowOwnerExists ||
            _entities.EntityAdapters<PumpkinHeadBossRoomEntity>().Count() != 0 ||
            _entities.EntityAdapters<PumpkinHeadFollowerRoomEntity>().Count() != 1 ||
            _entities.Entities<PumpkinHeadBoss>().Single() != pumpkin ||
            _entities.Entities<BossShadowEffect>().Contains(pumpkinShadow) ||
            pumpkin.GhostDeathCounter != 117,
            "The body and its shadow retire on the next visit, with presentation retained by the ghost.");
        Vector2 expectedGhostExplosionPosition = pumpkin.GhostPosition.Floor();
        StepPumpkinEntities(117);
        BossDeathExplosionEffect pumpkinExplosion =
            _entities.Entities<BossDeathExplosionEffect>().Single();
        FailIf(
            _entities.Entities<PumpkinHeadBoss>().Count != 0 ||
            pumpkinExplosion.BossId != 0x78 ||
            pumpkinExplosion.Position != expectedGhostExplosionPosition || pumpkinExplosion.AnimationDuration != 78 ||
            pumpkinExplosion.CurrentTextureSize != new Vector2(48, 48) ||
            pumpkinExplosion.CurrentDrawOffset != new Vector2(-24, -24) ||
            _saveData.HasRoomFlag(4, 0x13, OracleSaveData.RoomFlag80) ||
            _entities.Entities<GroundTreasurePickup>().Count != 0 ||
            _entities.Entities<EnemyDeathPuffEffect>().Count != 0 ||
            pumpkinDeathEvents != 0 ||
            !_entities.LinkCollisionsAndMenuDisabled ||
            _sound.PlayRequestsFor(SoundId.SndBigExplosion) != 1 ||
            _sound.PlayRequestsFor(SoundId.MusSpiritsGrave) != 1 ||
            _sound.ActiveMusic != SoundId.MusSpiritsGrave,
            "Pumpkin Head did not enter the source 78-update, enemy-counting " +
            "boss explosion before its Heart Container reward " +
            $"(bosses={_entities.Entities<PumpkinHeadBoss>().Count}, " +
            $"bossId=${pumpkinExplosion.BossId:x2}, " +
            $"duration={pumpkinExplosion.AnimationDuration}, " +
            $"flag={_saveData.HasRoomFlag(4, 0x13, OracleSaveData.RoomFlag80)}, " +
            $"treasures={_entities.Entities<GroundTreasurePickup>().Count}, " +
            $"sounds={_sound.PlayRequestsFor(SoundId.SndBigExplosion)}).");
        _entities.EnemyDefeated -= RecordPumpkinDeath;
        StepEntities(78);
        FailIf(
            _entities.Entities<BossDeathExplosionEffect>().Count != 1 ||
            _saveData.HasRoomFlag(4, 0x13, OracleSaveData.RoomFlag80),
            "Pumpkin Head's terminal boss-explosion frame did not retain the " +
            "enemy count for its complete source duration.");
        int pumpkinDropRandomCalls = _entities.RandomCalls;
        // count release, flag, setcoords, spawn, then ROM jump/Link unlock.
        StepEntities(5);
        FailIf(
            _entities.Entities<BossDeathExplosionEffect>().Count != 0 ||
            !_saveData.HasRoomFlag(4, 0x13, OracleSaveData.RoomFlag80) ||
            _entities.Entities<GroundTreasurePickup>() is not
                [{
                    Record:
                    {
                        TreasureObject:
                            "TREASURE_OBJECT_HEART_CONTAINER_00",
                        CompletionOwner:
                            GroundTreasureCompletionOwner.SharedInteraction
                    }
                }] ||
            _entities.Entities<ItemDropEffect>().Count != 0 ||
            _entities.RandomCalls != pumpkinDropRandomCalls ||
            _entities.LinkCollisionsAndMenuDisabled ||
            _entities.PlayerMenusDisabled,
            "Pumpkin Head's boss explosion did not release its enemy count and " +
            "create the Heart Container without an item drop or RNG consumption " +
            "from its source `$ff no-drop record.");

        // the room-$12 subid-$00 object owns one room count and creates five
        // subid-$01 hands. Each hand calls enemyDie_uncounted; only the
        // exhausted spawner decrements that count and marks the placement.
        PrepareRoom(0x12);
        WallmasterCharacter wallmasterSpawner =
            _entities.Entities<WallmasterCharacter>().Single();
        Vector2[] wallmasterOpenTiles = (
            from y in Enumerable.Range(0, _currentRoom.HeightInTiles)
            from x in Enumerable.Range(0, _currentRoom.WidthInTiles)
            let center = new Vector2(x * 16 + 8, y * 16 + 8)
            where _currentRoom.GetTerrainInfo(center).Collision == 0
            select center).ToArray();
        Vector2 wallmasterSpawnTile = wallmasterOpenTiles.First();
        Vector2 wallmasterSafeTile = wallmasterOpenTiles
            .First(position =>
                position.DistanceTo(wallmasterSpawnTile) >= 64.0f);
        int wallmasterRoomEnemyCount = _entities.RoomEnemyCount;
        RecentEnemyDefeatsState wallmasterRecentBefore =
            _entities.CaptureDebugState().RecentEnemyDefeats;
        int wallmasterDeathEvents = 0;
        void RecordWallmasterDeath() => wallmasterDeathEvents++;
        _entities.EnemyDefeated += RecordWallmasterDeath;
        _sound.ClearPlayRequestAudit();

        for (int hand = 1; hand <= 5; hand++)
        {
            _player.WarpTo(wallmasterSpawnTile);
            for (int frame = 0;
                 frame < 240 &&
                 wallmasterSpawner.Child?.State != WallmasterState.Falling;
                 frame++)
            {
                StepEntities();
            }
            var defeatedWallmaster = wallmasterSpawner.Child ?? throw new InvalidOperationException("Wallmaster did not allocate its hand.");
            FailIf(
                defeatedWallmaster.State != WallmasterState.Falling,
                $"Wallmaster hand {hand} did not begin its delayed fall.");

            _player.WarpTo(wallmasterSafeTile);
            for (int frame = 0;
                 frame < 180 &&
                 defeatedWallmaster.State != WallmasterState.Grounded;
                 frame++)
            {
                StepEntities();
            }
            int remainingBeforeHit = wallmasterSpawner.Remaining;
            FailIf(
                defeatedWallmaster.State != WallmasterState.Grounded ||
                !_entities.ApplySwordHit(
                    defeatedWallmaster.CollisionBounds.Grow(1.0f),
                    defeatedWallmaster.Position + Vector2.Right * 16.0f,
                    damage: 20) ||
                _sound.PlayRequestsFor(
                    SoundId.SndDamageEnemy) != hand,
                $"Wallmaster hand {hand} was not hittable after landing " +
                "or did not request exactly one SND_DAMAGE_ENEMY.");
            for (int frame = 0;
                 frame < 60 &&
                 wallmasterSpawner.Remaining == remainingBeforeHit;
                 frame++)
            {
                StepEntities();
            }

            FailIf(
                wallmasterSpawner.Remaining != 5 - hand ||
                wallmasterDeathEvents != hand,
                $"Wallmaster hand {hand} did not emit one " +
                $"enemyDie_uncounted event (remaining=" +
                $"{wallmasterSpawner.Remaining}, events=" +
                $"{wallmasterDeathEvents}).");

            RecentEnemyDefeatsState handRecent =
                _entities.CaptureDebugState().RecentEnemyDefeats;
            FailIf(
                hand < 5 &&
                (_entities.RoomEnemyCount != wallmasterRoomEnemyCount ||
                 !handRecent.KilledEnemies.AsSpan().SequenceEqual(
                     wallmasterRecentBefore.KilledEnemies)),
                $"Wallmaster hand {hand} changed the spawner room count " +
                "or recent-defeat bit before all five hands were gone.");
        }

        // The parent visits before its later-slot child and retires on the next update.
        StepEntities();
        RecentEnemyDefeatsState wallmasterRecentAfter =
            _entities.CaptureDebugState().RecentEnemyDefeats;
        FailIf(
            _entities.Entities<WallmasterCharacter>().Count != 0 ||
            _entities.RoomEnemyCount != wallmasterRoomEnemyCount - 1 ||
            wallmasterDeathEvents != 5 ||
            wallmasterRecentAfter.KilledEnemies.AsSpan().SequenceEqual(
                wallmasterRecentBefore.KilledEnemies),
            "The exhausted Wallmaster spawner did not independently " +
            "decrement the room count and mark its recent-defeat bit " +
            "after five counter events.");
        _entities.EnemyDefeated -= RecordWallmasterDeath;
        _entities.LoadRoom(4, _world.LoadRoom(4, 0x12));
        FailIf(
            _entities.Entities<WallmasterCharacter>().Count != 0,
            "The Wallmaster spawner recent-defeat mark did not suppress " +
            "room 4:12 on immediate re-entry.");

        // reload without the transient mark and verify delayed drop, Link
        // capture, lift, and dungeon-entry warp.
        PrepareRoom(0x12);
        WallmasterCharacter wallmaster =
            _entities.Entities<WallmasterCharacter>().Single();
        Vector2 blockedSpawn = (
            from y in Enumerable.Range(0, _currentRoom.HeightInTiles)
            from x in Enumerable.Range(0, _currentRoom.WidthInTiles)
            let center = new Vector2(x * 16 + 8, y * 16 + 8)
            where _currentRoom.IsSolid(center)
            select center).First();
        _player.WarpTo(blockedSpawn);
        _sound.ClearPlayRequestAudit();
        StepEntities(181);
        FailIf(
            wallmaster.State != WallmasterState.Waiting ||
            wallmaster.Counter != 120 || wallmaster.Visible ||
            _sound.PlayRequestsFor(SoundId.SndFallInHole) != 0,
            "Room 4:12 Wallmaster spawner did not reject Link's solid tile " +
            "and reload its 120-update delay.");
        _player.WarpTo(new Vector2(0x78, 0x78));
        StepEntities(121);
        var activeHand = wallmaster.Child ?? throw new InvalidOperationException("Wallmaster did not allocate its hand.");
        FailIf(
            _player.CutsceneControlled ||
            _sound.PlayRequestsFor(SoundId.SndBossDead) != 0 ||
            _sound.PlayRequestsFor(SoundId.SndFallInHole) != 1,
            "Room 4:12 Wallmaster collided with Link while still $60 pixels overhead.");
        for (int frame = 0; frame < 180 &&
             activeHand.State != WallmasterState.Grounded;
             frame++)
        {
            StepEntities();
        }
        StepEntities(12);
        FailIf(
            !_player.CutsceneControlled || _player.Visible ||
            _sound.PlayRequestsFor(SoundId.SndBossDead) != 1,
            "Room 4:12 Wallmaster did not capture and hide Link with the " +
            "original immediate capture sound after landing.");
        for (int frame = 0; frame < 120 && _rooms.CurrentRoom.Id == 0x12; frame++)
            StepEntities();
        FailIf(
            _rooms.ActiveGroup != 4 || _rooms.CurrentRoom.Id != 0x24 ||
            !_transitions.IsTransitioning ||
            _sound.PlayRequestsFor(SoundId.SndBossDead) != 1,
            "Room 4:12 Wallmaster did not request its $24/$87 fall destination " +
            $"(group={_rooms.ActiveGroup:x}, room=${_rooms.CurrentRoom.Id:x2}, " +
            $"transitioning={_transitions.IsTransitioning}, state={activeHand.State}, " +
            $"counter={activeHand.Counter}, z=${activeHand.ZFixed:x}, " +
            $"warp={activeHand.WarpRequested}, sound=" +
            $"{_sound.PlayRequestsFor(SoundId.SndBossDead)}).");
        for (int frame = 0; frame < 40 && _transitions.IsTransitioning; frame++)
            _transitions.Update(update);
        FailIf(
            _transitions.IsTransitioning || !_player.Visible,
            "Wallmaster destination transition did not finish.");

        // exercise the complete INTERAC_ESSENCE sequence last because it
        // intentionally mutates the live validation inventory's essence bit.
        _saveData.SetRoomFlag(4, 0x11, OracleSaveData.RoomFlagItem, false);
        PrepareRoom(0x11);
        DungeonEssence essence =
            _entities.Entities<DungeonEssence>().Single();
        bool observedHiddenGlow = false;
        bool observedVisibleGlowAfterToggle = false;
        for (int frame = 0; frame < 8; frame++)
        {
            StepEntities();
            if (!essence.GlowVisible && essence.GlowFrameIndex == 1)
                observedHiddenGlow = true;
            if (observedHiddenGlow &&
                essence.GlowVisible && essence.GlowFrameIndex == 3)
            {
                observedVisibleGlowAfterToggle = true;
            }
        }
        FailIf(
            !observedHiddenGlow || !observedVisibleGlowAfterToggle,
            "The Eternal Spirit glow did not use animation 3's two-update " +
            "eight-cell frames and parameter-driven visibility toggles.");
        _player.WarpTo(new Vector2(0x78, 0x3a));
        _player.Face(Vector2I.Up);
        _sound.ClearPlayRequestAudit();
        for (int frame = 0; frame < 180 && !_dialogue.IsOpen; frame++)
        {
            StepEntities();
            _roomEvents.Update(update);
        }
        FailIf(
            !_dialogue.IsOpen || !essence.ReadyForDialogue ||
            _player.IsHoldingItemTwoHands ||
            !_saveData.HasRoomFlag(4, 0x11, OracleSaveData.RoomFlagItem) ||
            (_inventory.Essences & 0x01) == 0 ||
            _sound.PlayRequestsFor(SoundId.MusGetEssence) != 1 ||
            _sound.ActiveMusic != SoundId.MusGetEssence,
            "The Eternal Spirit did not fall, request the two-hand state, show " +
            "TX_000e, set D1's item bit, and start MUS_GET_ESSENCE.");
        _player.AdvanceApplicationUpdate();
        FailIf(_player.IsHoldingItemTwoHands, "State04 consumption must not initialize the pose.");
        _player.AdvanceApplicationUpdate();
        FailIf(!_player.IsHoldingItemTwoHands, "State04 initialization must select the two-hand pose.");
        _dialogue.Close();
        bool checkedLiveEnergyBeadTexture = false;
        bool[] observedEnergyBead = new bool[8];
        bool[] observedEnergyBeadRestart = new bool[8];
        for (int frame = 0; frame < 64; frame++)
        {
            StepEntities();
            _roomEvents.Update(update);
            var beads = _entities.Entities<BlueEnergyBeadRoomEntity>();
            if (!checkedLiveEnergyBeadTexture && beads.FirstOrDefault(bead =>
                    bead.Index == 0 && bead.Initialized && !bead.FlightActive) is { } firstBead)
            {
                // The live PART's state-zero animation owns this texture before its first flight.
                using Image liveEnergyBeadImage = firstBead.CurrentTexture.GetImage();
                FailIf(!liveEnergyBeadImage.GetData().AsSpan().SequenceEqual(energyBeadFirstImage.GetData()),
                    "The actual Eternal Spirit energy-bead compositor ignored the source polarity.");
                checkedLiveEnergyBeadTexture = true;
            }
            for (int index = 0; index < observedEnergyBead.Length; index++)
            {
                if (beads.Any(bead => bead.Index == index && !bead.Finished && bead.Visible))
                    observedEnergyBead[index] = true;
                else if (observedEnergyBead[index])
                    observedEnergyBeadRestart[index] = true;
            }
        }
        FailIf(
            !essence.SwirlActive || !checkedLiveEnergyBeadTexture ||
            observedEnergyBead.Any(observed => !observed) ||
            observedEnergyBeadRestart.Any(observed => !observed),
            "The Eternal Spirit's eight inward energy beads did not consume " +
            "their terminal $ff frames, disappear, and restart from the perimeter.");
        for (int frame = 0; frame < 520 && !_transitions.IsTransitioning; frame++)
        {
            StepEntities();
            _roomEvents.Update(update);
        }
        FailIf(
            !_transitions.IsTransitioning || essence.SwirlActive ||
            _roomEvents.Get<DungeonEssenceEvent>().TracksEssence ||
            !_player.IsHoldingItemTwoHands ||
            _sound.PlayRequestsFor(SoundId.SndDropEssence) != 1 ||
            _sound.PlayRequestsFor(SoundId.SndCtrlSlowFadeOut) != 1 ||
            _sound.PlayRequestsFor(SoundId.MusGetEssence) != 1 ||
            _sound.PlayRequestsFor(SoundId.MusEssence) != 1 ||
            _sound.PlayRequestsFor(SoundId.SndEnergyThing) != 1 ||
            _sound.PlayRequestsFor(SoundId.SndFadeOut) != 4 ||
            _sound.PlayRequestsFor(SoundId.SndCtrlStopMusic) != 0,
            "The Eternal Spirit's 360/20/20/40/30 sequence, held pose, or " +
            "sound cadence diverged, or its completed event retained the " +
            "source interaction.");
        _transitions.Update(update);
        FailIf(
            !_player.IsHoldingItemTwoHands,
            "Link released the Eternal Spirit pose during the source-room white fade.");
        for (int frame = 0; frame < 170 && _transitions.IsTransitioning; frame++)
            _transitions.Update(update);
        FailIf(
            _transitions.IsTransitioning || _rooms.ActiveGroup != 0 ||
            _rooms.CurrentRoom.Id != 0x8d ||
            _currentRoom.Id != 0x8d ||
            _roomView.BackgroundFadeAlpha != 0.0f ||
            _player.IsHoldingItemTwoHands,
            "D1's Essence did not finish the delayed white warp to 0:8d/$26 cleanly.");

        PrepareRoom(0x11);
        DungeonEssence collectedEssence =
            _entities.Entities<DungeonEssence>().Single();
        StepEntities(); // native state0 recreates the persistent pedestal.
        FailIf(
            !collectedEssence.Collected ||
            _currentRoom.GetTerrainInfo(new Vector2(0x78, 0x28)).Collision != 0x0f ||
            !collectedEssence.BlocksLink(new Vector2(0x78, 0x28)),
            "Collected D1 Essence re-entry did not retain subid-$01's pedestal " +
            "and packed-position $0f collision while deleting only the essence/glow.");

        // common subid-$00 species are not owned by D1. Room 4:ed is outside
        // the old 4:10-$25 factory gate and contains six fixed Ropes.
        PrepareRoom(0xed);
        FailIf(
            _entities.Entities<RopeCharacter>().Count != 6,
            "Common ENEMY_ROPE $10:$00 did not instantiate outside " +
            "Spirit's Grave in room 4:ed.");

        // dungeon $0b's room 4:c5 uses the same common Wallmaster handler but
        // dungeonData0b sends Link to $ce, not Spirit's Grave entrance $24.
        FailIf(
            _rooms.DungeonMaps.GetDungeon(1).WallmasterDestinationRoom != 0x24 ||
            _rooms.DungeonMaps.GetDungeon(0x0b).WallmasterDestinationRoom != 0xce,
            "Imported dungeon Wallmaster destinations lost dungeon01=$24 " +
            "or dungeon0b=$ce.");
        PrepareRoom(0xc5);
        WallmasterCharacter laterWallmaster =
            _entities.Entities<WallmasterCharacter>().Single();
        FailIf(
            laterWallmaster.Remaining != 2,
            "Room 4:c5 did not preserve the Wallmaster spawner's source " +
            $"count 2 (got {laterWallmaster.Remaining}).");
        Vector2 laterOpenTile = (
            from y in Enumerable.Range(0, _currentRoom.HeightInTiles)
            from x in Enumerable.Range(0, _currentRoom.WidthInTiles)
            let center = new Vector2(x * 16 + 8, y * 16 + 8)
            where _currentRoom.GetTerrainInfo(center).Collision == 0
            select center).First();
        _player.WarpTo(laterOpenTile);
        StepEntities(181);
        for (int frame = 0; frame < 180 &&
             laterWallmaster.Child?.State != WallmasterState.Grounded;
             frame++)
        {
            StepEntities();
        }
        StepEntities(12);
        for (int frame = 0;
             frame < 120 && _rooms.CurrentRoom.Id == 0xc5;
             frame++)
        {
            StepEntities();
        }
        FailIf(
            _rooms.ActiveGroup != 4 || _rooms.CurrentRoom.Id != 0xce ||
            !_transitions.IsTransitioning,
            "Common Wallmaster in dungeon $0b room 4:c5 did not request " +
            $"its imported $ce destination (group={_rooms.ActiveGroup:x1}, " +
            $"room=${_rooms.CurrentRoom.Id:x2}).");
        for (int frame = 0; frame < 40 && _transitions.IsTransitioning; frame++)
            _transitions.Update(update);
        FailIf(
            _transitions.IsTransitioning || !_player.Visible,
            "Dungeon $0b Wallmaster destination transition did not finish.");

        RestoreFlags();
        _player.EndCutsceneControl();
        _player.EndGetItemTwoHandPose();
        _player.Visible = true;
        LoadValidationRoom(0, 0x00);

        GD.Print("Validated complete Spirit's Grave dungeon01 coverage: all 22 rooms, " +
            "eight chests, small/boss doors, Moblins/Ropes/Ghini/Wallmasters " +
            "with ordinary accepted-hit damage sounds, " +
            "platforms, torch/dry side-passage traversal/cube puzzles, linked burnable wall, layout-only entry " +
            "shutter, falling rewards, " +
            "Giant Ghini, Pumpkin Head, Heart Container, Eternal Spirit sequence, " +
            "exit warp, shared room 4:ed Ropes, and dungeon0b Wallmaster destination $ce.");
    }
}

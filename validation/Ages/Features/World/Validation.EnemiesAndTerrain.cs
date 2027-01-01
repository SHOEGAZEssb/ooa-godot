using System.IO;

namespace Oracles;

public sealed partial class ValidationRoot
{
    private static List<RoomObjectRecord> EnemyPlacements(
        EnemyDatabase database,
        int id,
        params int[] subids)
    {
        var placements = new List<RoomObjectRecord>();
        for (int group = 0; group < 6; group++)
        for (int room = 0; room < 0x100; room++)
        {
            placements.AddRange(
                RoomEnemyPlacements(database, group, room, id, subids));
        }
        return placements;
    }

    private static List<RoomObjectRecord> RoomEnemyPlacements(
        EnemyDatabase database,
        int group,
        int room,
        int id,
        params int[] subids) =>
        database.GetRoomObjects(group, room)
            .Where(source =>
                source.Kind is RoomObjectKind.RandomEnemy or
                    RoomObjectKind.FixedEnemy &&
                source.Id == id &&
                subids.Contains(source.SubId))
            .ToList();

    private static KeeseDefinition ResolveKeese(
        EnemyDatabase database,
        RoomObjectRecord source) =>
        database.TryGetKeeseDefinition(source, out KeeseDefinition record)
            ? record
            : throw new InvalidOperationException(
                $"{source.Source} has no typed Keese definition.");

    private static OctorokRecord ResolveOctorok(
        EnemyDatabase database,
        RoomObjectRecord source) =>
        database.TryGetOctorokDefinition(source, out OctorokRecord record)
            ? record
            : throw new InvalidOperationException(
                $"{source.Source} has no typed Octorok definition.");

    private static StalfosRecord ResolveStalfos(
        EnemyDatabase database,
        RoomObjectRecord source) =>
        database.TryGetStalfosDefinition(source, out StalfosRecord record)
            ? record
            : throw new InvalidOperationException(
                $"{source.Source} has no typed Stalfos definition.");

    private static ImportedEnemyDefinition ResolveZol(
        EnemyDatabase database,
        RoomObjectRecord source) =>
        source.Id == EnemyId.Zol && database.TryGetImportedEnemyDefinition(source, out ImportedEnemyDefinition record)
            ? record
            : throw new InvalidOperationException(
                $"{source.Source} has no typed Zol definition.");

    private static CrowRecord ResolveCrow(
        EnemyDatabase database,
        RoomObjectRecord source) =>
        database.TryGetCrowDefinition(source, out CrowRecord record)
            ? record
            : throw new InvalidOperationException(
                $"{source.Source} has no typed Crow definition.");

    [Godot.IgnoreMember]
    private void ValidatePeahat()
    {
        var database = new EnemyDatabase(AgesGameContent.AssetRoot);
        RoomObjectRecord source = RoomEnemyPlacements(
            database, 4, 0x2e, EnemyId.Peahat, 0x00).Single();
        ImportedEnemyDefinition record = database.ImportedEnemy(EnemyId.Peahat);
        EnemyCombatSourceDescriptor combatSource =
            database.EnemyHandlers.ResolveHandler(source)
                .CombatSource(source, killableEnemyIndex: 1);
        OracleRoomData room = _world.LoadRoom(4, 0x2e);

        Vector2? solidSpawn = null;
        for (int y = 8; y < room.Height && solidSpawn is null; y += 16)
        for (int x = 8; x < room.Width; x += 16)
        {
            var candidate = new Vector2(x, y);
            if (room.IsSolid(candidate) &&
                room.GetTerrainInfo(candidate).Hazard == HazardType.None)
            {
                solidSpawn = candidate;
                break;
            }
        }
        FailIf(
            solidSpawn is null,
            "Wing Dungeon room 4:2e has no non-hazard solid metatile for " +
            "ENEMY_PEAHAT $3e:$00 takeoff validation.");

        var random = new OracleRandom();
        var peahat = new PeahatCharacter();
        peahat.Initialize(record, room, solidSpawn.Value, random);
        peahat.UpdateFrame();
        peahat.UpdateFrame();
        FailIf(
            peahat.State != PeahatState.Accelerating ||
            peahat.Counter != 0x7f || peahat.ZHigh != 0 || peahat.ZIndex != 11,
            "ENEMY_PEAHAT $3e:$00 did not enter its source $7f-update " +
            "acceleration state from room 4:2e.");

        for (int update = 0; update < 61; update++)
            peahat.UpdateFrame();
        FailIf(
            peahat.Counter != 0x42 || peahat.Position != solidSpawn.Value,
            "ENEMY_PEAHAT $3e:$00 moved before counter $41 or escaped the " +
            "solid-spawn fixture early.");

        peahat.UpdateFrame();
        Vector2 firstTakeoffPosition =
            solidSpawn.Value + new Vector2(0.0f, -0.125f);
        FailIf(
            peahat.Counter != 0x41 || peahat.ZHigh != 0 ||
            peahat.Position != firstTakeoffPosition,
            $"ENEMY_PEAHAT $3e:$00 did not apply its first raw SPEED_20 " +
            $"step through solid terrain in room 4:2e; position=" +
            $"{peahat.Position}, expected={firstTakeoffPosition}.");

        for (int update = 0; update < 16; update++)
            peahat.UpdateFrame();
        FailIf(
            peahat.Counter != 0x31 || peahat.ZHigh != 0,
            "ENEMY_PEAHAT $3e:$00 left ground height before source " +
            "speed-table index 5.");
        peahat.UpdateFrame();
        FailIf(
            peahat.Counter != 0x30 || peahat.ZHigh != -1,
            "ENEMY_PEAHAT $3e:$00 did not begin its source Z -1 ascent at " +
            "counter $30.");

        for (int update = 0; update < 47; update++)
            peahat.UpdateFrame();
        FailIf(
            peahat.Counter != 1 || peahat.ZHigh != -6,
            "ENEMY_PEAHAT $3e:$00 did not reach source Z -6 on the final " +
            "acceleration update.");
        peahat.UpdateFrame();
        FailIf(
            peahat.State != PeahatState.Flying || peahat.ZHigh != -6 ||
            random.Calls != 3,
            "ENEMY_PEAHAT $3e:$00 did not enter top-speed flight at Z -6 " +
            "with the source counter/angle RNG order.");

        var soundRequests = new List<int>();
        var airborne = new PeahatRoomEntity(
            peahat, combatSource, soundRequests.Add);
        var spawns = new List<RoomEntitySpawn>();
        int airborneHealth = peahat.Health;
        bool airborneHit = airborne.ApplySwordHit(
            peahat.CollisionBounds.Grow(1.0f),
            peahat.Position + Vector2.Down * 16.0f,
            1,
            EnemyKnockbackStrength.Low,
            spawns);
        FailIf(
            airborneHit || peahat.Health != airborneHealth ||
            peahat.InvincibilityCounter != 0 || spawns.Count != 0 ||
            soundRequests.Count != 0,
            "Airborne ENEMY_PEAHAT $3e:$00 accepted sword damage, " +
            "invincibility, a death spawn, or SND_DAMAGE_ENEMY despite " +
            "ENEMYCOLLISION_PEAHAT.");

        var groundedPeahat = new PeahatCharacter();
        groundedPeahat.Initialize(
            record, room, solidSpawn.Value, new OracleRandom());
        groundedPeahat.UpdateFrame();
        var grounded = new PeahatRoomEntity(
            groundedPeahat, combatSource, soundRequests.Add);
        soundRequests.Clear();
        bool groundedHit = grounded.ApplySwordHit(
            groundedPeahat.CollisionBounds.Grow(1.0f),
            groundedPeahat.Position + Vector2.Down * 16.0f,
            1,
            EnemyKnockbackStrength.Low,
            spawns);
        FailIf(
            !groundedHit || groundedPeahat.Health != record.Health - 1 ||
            groundedPeahat.InvincibilityCounter != 0x20 ||
            soundRequests.Count != 1 ||
            soundRequests[0] != SoundId.SndDamageEnemy,
            "Grounded ENEMY_PEAHAT $3e:$00 did not retain the vulnerable " +
            "sword-no-knockback collision path.");

        peahat.Free();
        groundedPeahat.Free();
        GD.Print(
            "Validated ENEMY_PEAHAT $3e:$00 raw terrain-independent takeoff, " +
            "source Z 0/-1 through -6 curve, flight RNG handoff, airborne " +
            "sword immunity, and grounded vulnerability.");
    }

    [Godot.IgnoreMember]
    private void ValidateTokayIslandEnemies()
    {
        var database = new EnemyDatabase(AgesGameContent.AssetRoot);
        int[] crescentPresentRooms = [0xb9, 0xc9, 0xcb];
        int[] crescentPastRooms = [0xab, 0xca, 0xcc, 0xdb];
        List<RoomObjectRecord> sandCrabPlacements = crescentPresentRooms
            .SelectMany(room => database.GetRoomObjects(0, room))
            .Where(source => source is
            {
                Id: 0x1a,
                SubId: 0x00,
                Kind: RoomObjectKind.RandomEnemy or
                    RoomObjectKind.FixedEnemy
            })
            .ToList();
        List<RoomObjectRecord> leeverPlacements = crescentPastRooms
            .SelectMany(room => database.GetRoomObjects(1, room))
            .Where(source => source is
            {
                Id: 0x0b,
                SubId: 0x00,
                Kind: RoomObjectKind.RandomEnemy or
                    RoomObjectKind.FixedEnemy
            })
            .ToList();
        FailIf(
            sandCrabPlacements.Count != 3 ||
            sandCrabPlacements.Sum(source => source.Count) != 5 ||
            leeverPlacements.Count != 4 ||
            leeverPlacements.Sum(source => source.Count) != 4 ||
            sandCrabPlacements.SingleOrDefault(source => source.Room == 0xcb)
                is not { Kind: RoomObjectKind.FixedEnemy, Y: 0x28, X: 0x38 },
            "Crescent Island lost ENEMY_SAND_CRAB $1a:$00 in present rooms " +
            "0:b9/c9/cb or ENEMY_LEEVER $0b:$00 in past rooms " +
            "1:ab/ca/cc/db.");

        ImportedEnemyDefinition leeverRecord = database.ImportedEnemy(EnemyId.Leever);
        OracleRoomData pastRoom = _world.LoadRoom(1, 0xab);
        int[] expectedOffsets =
        [
            -0x30, -0x40, -0x50, -0x50,
            0x03, 0x04, 0x05, 0x05,
            0x30, 0x40, 0x50, 0x50,
            -0x03, -0x04, -0x05, -0x05
        ];
        Vector2I[] facings =
            [Vector2I.Up, Vector2I.Right, Vector2I.Down, Vector2I.Left];
        Vector2 linkPosition = default;
        Vector2 expectedSpawn = default;
        Vector2I linkFacing = default;
        int spawnFrame = -1;
        for (int tileY = 0; tileY < 8 && spawnFrame < 0; tileY++)
        for (int tileX = 0; tileX < 10 && spawnFrame < 0; tileX++)
        for (int direction = 0; direction < 4 && spawnFrame < 0; direction++)
        for (int frame = 0; frame < 4; frame++)
        {
            int linkPacked = tileY * 0x10 + tileX;
            int candidate = unchecked((byte)(
                linkPacked + expectedOffsets[direction * 4 + frame]));
            int candidateY = candidate >> 4;
            int candidateX = candidate & 0x0f;
            if (candidateY >= 8 || candidateX >= 10)
                continue;
            var point = new Vector2(
                candidateX * 16 + 8, candidateY * 16 + 8);
            if (pastRoom.GetTerrainInfo(point) is not
                { Collision: 0, Hazard: HazardType.None })
                continue;
            linkPosition = new Vector2(tileX * 16 + 8, tileY * 16 + 8);
            expectedSpawn = point;
            linkFacing = facings[direction];
            spawnFrame = frame;
            break;
        }
        FailIf(
            spawnFrame < 0,
            "Room 1:ab has no source-valid Link-relative Leever spawn cell.");

        var leeverRandom = new OracleRandom();
        var leever = new LeeverCharacter();
        leever.Initialize(
            leeverRecord, pastRoom, expectedSpawn, leeverRandom);
        leever.UpdateFrame(linkPosition, linkFacing, spawnFrame);
        FailIf(
            leever.State != LeeverState.Underground ||
            leever.Counter != 0x10 || leever.Visible ||
            leever.CollisionEnabled || leeverRandom.Calls != 2,
            "ENEMY_LEEVER $0b:$00 did not consume one source RNG call for " +
            $"its initial hidden $10-update delay after common+counter draws; state={leever.State}, " +
            $"counter=${leever.Counter:x2}, visible={leever.Visible}, " +
            $"collision={leever.CollisionEnabled}, rng={leeverRandom.Calls}.");
        for (int update = 0; update < 15; update++)
            leever.UpdateFrame(linkPosition, linkFacing, spawnFrame);
        FailIf(
            leever.State != LeeverState.Underground || leever.Counter != 1,
            "ENEMY_LEEVER $0b:$00 crossed its underground zero boundary early.");
        leever.UpdateFrame(linkPosition, linkFacing, spawnFrame);
        FailIf(
            leever.State != LeeverState.Emerging ||
            leever.Position != expectedSpawn || !leever.Visible ||
            leever.CollisionEnabled || leeverRandom.Calls != 2,
            $"ENEMY_LEEVER $0b:$00 did not emerge at the source facing/frame " +
            $"offset in room 1:ab; position={leever.Position}, " +
            $"expected={expectedSpawn}.");
        for (int update = 0; update < 27; update++)
            leever.UpdateFrame(linkPosition, linkFacing, spawnFrame);
        FailIf(
            leever.State != LeeverState.Emerging ||
            leever.CollisionEnabled || leeverRandom.Calls != 2,
            "ENEMY_LEEVER $0b:$00 enabled collision before its complete " +
            "source emergence animation.");
        leever.UpdateFrame(linkPosition, linkFacing, spawnFrame);
        FailIf(
            leever.State != LeeverState.Chasing ||
            leever.Counter != 0xa8 || !leever.CollisionEnabled ||
            leeverRandom.Calls != 3,
            "ENEMY_LEEVER $0b:$00 did not enter collision-enabled chasing " +
            "with the source $70+($38 RNG mask) counter.");

        RoomObjectRecord leeverSource = leeverPlacements[0];
        var sounds = new List<int>();
        var leeverEntity = new LeeverRoomEntity(
            leever,
            database.EnemyHandlers.ResolveHandler(leeverSource)
                .CombatSource(leeverSource, killableEnemyIndex: 1),
            sounds.Add);
        var spawns = new List<RoomEntitySpawn>();
        bool leeverHit = leeverEntity.ApplySwordHit(
            leever.CollisionBounds.Grow(1),
            leever.Position + Vector2.Left * 12,
            1,
            EnemyKnockbackStrength.Normal,
            spawns);
        FailIf(
            !leeverHit || leever.Health != 2 ||
            leever.InvincibilityCounter != 0x15 ||
            leever.KnockbackCounter != 0x0b ||
            sounds is not [SoundId.SndDamageEnemy] ||
            spawns.Count != 0,
            "Collision-enabled ENEMY_LEEVER $0b:$00 did not use standard " +
            "damage, invincibility, and knockback handling.");

        ImportedEnemyDefinition crabRecord = database.ImportedEnemy(EnemyId.SandCrab);
        OracleRoomData presentRoom = _world.LoadRoom(0, 0xcb);
        var crabRandom = new OracleRandom();
        var crab = new SandCrabCharacter();
        var crabStart = new Vector2(0x38, 0x28);
        crab.Initialize(crabRecord, presentRoom, crabStart, crabRandom);
        crab.UpdateFrame();
        crab.UpdateFrame();
        FailIf(
            crab.State != SandCrabState.Moving || crab.Angle != 0x10 ||
            crab.Counter != 0x40 || crab.SpeedRaw != 0x0a ||
            crabRandom.Calls != 2,
            "ENEMY_SAND_CRAB $1a:$00 did not derive its down/$40/SPEED_40 " +
            "route from the source high/low RNG bytes.");
        crab.UpdateFrame();
        FailIf(
            crab.State != SandCrabState.Moving ||
            crab.Counter != 0x3f ||
            crab.Position != crabStart + new Vector2(0, 0.25f),
            $"ENEMY_SAND_CRAB $1a:$00 must keep walking after a fractional SPEED_40 step, position={crab.Position}.");

        OracleRoomData shoreRoom = _world.LoadRoom(0, 0xb9);
        var shoreRandom = new OracleRandom();
        for (int call = 0; call < 6; call++)
            shoreRandom.Next();
        var shoreCrab = new SandCrabCharacter();
        var shorePosition = new Vector2(0x46, 0x28);
        shoreCrab.Initialize(
            crabRecord, shoreRoom, shorePosition, shoreRandom);
        shoreCrab.UpdateFrame();
        shoreCrab.UpdateFrame();
        FailIf(
            shoreCrab.Angle != 0x18 ||
            shoreRoom.GetTerrainInfo(new Vector2(0x3f, 0x28)) is not
                { Collision: 0x10, Hazard: HazardType.Water },
            "Room 0:b9 did not provide the source left-facing Sand Crab " +
            "ocean-boundary fixture.");
        shoreCrab.UpdateFrame();
        FailIf(
            shoreCrab.State != SandCrabState.ChoosingDirection ||
            shoreCrab.Position != shorePosition,
            $"ENEMY_SAND_CRAB $1a:$00 crossed SPECIALCOLLISION_HOLE $10 " +
            $"during ecom_applyVelocityForSideviewEnemyNoHoles; " +
            $"position={shoreCrab.Position}.");

        EnemyCombatSourceDescriptor crabCombat = database.EnemyHandlers
            .ResolveHandler(sandCrabPlacements[0])
            .CombatSource(sandCrabPlacements[0], killableEnemyIndex: 1);
        EnemyShieldBumpResponse? woodenShieldBump =
            crabCombat.ShieldBumpResponse(shieldLevel: 1);
        bool shieldBump = woodenShieldBump is { } crabBump &&
            shoreCrab.TryApplyCollisionBump(
                shoreCrab.CollisionBounds,
                shoreCrab.Position + Vector2.Right * 12,
                crabBump.EnemyStrength);
        for (int update = 0; update < 11; update++)
            shoreCrab.UpdateFrame();
        var bumpedPosition = new Vector2(0x30, 0x28);
        FailIf(
            !shieldBump || shoreCrab.KnockbackCounter != 0 ||
            shoreCrab.Position != bumpedPosition ||
            shoreRoom.GetTerrainInfo(shoreCrab.Position) is not
                { Collision: 0x10, Hazard: HazardType.Water },
            $"The wooden-shield ENEMYDMG_$14 path did not preserve the " +
            $"original Sand Crab ocean-bump bug; position={shoreCrab.Position}, " +
            $"counter={shoreCrab.KnockbackCounter}.");
        shoreCrab.UpdateFrame();
        shoreCrab.UpdateFrame();
        FailIf(
            shoreCrab.Position != bumpedPosition ||
            shoreCrab.State != SandCrabState.ChoosingDirection,
            "A shield-bumped ENEMY_SAND_CRAB $1a:$00 walked farther through " +
            "ocean after returning to its no-holes movement state.");

        LoadValidationRoom(0, 0xb9);
        FailIf(
            _entities.Entities<SandCrabCharacter>().Count != 2,
            "Room 0:b9 did not construct its two ordered Tokay Island " +
            "ENEMY_SAND_CRAB $1a:$00 instances.");

        int randomCallsBeforePreload = _entities.RandomCalls;
        _entities.BeginScreenTransition(
            1,
            pastRoom,
            Vector2.Left * pastRoom.Width);
        _entities.AdvanceEntityFrames(FixedUpdateClock.UpdateDelta, _player);
        LeeverCharacter incomingLeever =
            _entities.Entities<LeeverCharacter>().Single();
        FailIf(
            incomingLeever.State != LeeverState.Underground ||
            incomingLeever.Visible ||
            incomingLeever.Counter is not (0x10 or 0x30 or 0x50 or 0x70) ||
            _entities.RandomCalls <= randomCallsBeforePreload ||
            incomingLeever.TransitionDrawOffset !=
                Vector2.Left * pastRoom.Width,
            "Room 1:ab did not resolve its hidden ENEMY_LEEVER $0b:$00 " +
            "state-0 RNG/counter/presentation during destination preload.");
        int frozenLeeverCounter = incomingLeever.Counter;
        int frozenPreloadRandomCalls = _entities.RandomCalls;
        _entities.AdvanceEntityFrames(1.0, _player);
        FailIf(
            incomingLeever.State != LeeverState.Underground ||
            incomingLeever.Visible ||
            incomingLeever.Counter != frozenLeeverCounter ||
            _entities.RandomCalls != frozenPreloadRandomCalls,
            "Room 1:ab advanced its hidden ENEMY_LEEVER $0b:$00 state $08 " +
            "while the destination room was still scrolling.");
        _entities.FinishScreenTransition();

        leever.Free();
        crab.Free();
        shoreCrab.Free();
        GD.Print(
            "Validated non-dungeon Tokay Island ENEMY_LEEVER $0b:$00 and " +
            "ENEMY_SAND_CRAB $1a:$00 placements, source RNG/counter order, " +
            "Leever emergence collision boundary, fractional crab movement, " +
            "normal ocean blocking, the shield-bump ocean bug, combat, and " +
            "ordered room construction including hidden Leever preload.");
    }

    [Godot.IgnoreMember]
    private void ValidateObjectSpeedTable()
    {
        OracleObjectSpeedTable speeds = OracleObjectSpeedTable.Shared;
        (int Speed, int Fixed, int Angle, int Y, int X)[] sourceSamples =
        [
            (0x05, 0x020, 0x03, -26, 17),
            (0x14, 0x080, 0x1a, -48, -118),
            (0x1e, 0x0c0, 0x07, -37, 188),
            (0x28, 0x100, 0x04, -181, 181),
            (0x32, 0x140, 0x13, 266, -177),
            (0x50, 0x200, 0x04, -362, 362),
            (0x78, 0x300, 0x1f, -753, -149)
        ];
        foreach ((int speed, int fixedMagnitude, int angle, int y, int x)
            in sourceSamples)
        {
            OracleObjectVelocity velocity = speeds.Get(speed, angle);
            FailIf(
                velocity.Speed != speed ||
                velocity.SpeedFixed != fixedMagnitude ||
                velocity.Angle != angle ||
                velocity.YFixed != y ||
                velocity.XFixed != x,
                $"bank3.objectSpeedTable speed ${speed:x2}, angle " +
                $"${angle:x2} did not retain independent signed 8.8 source " +
                $"vector ({y},{x}).");
        }

        for (int speedIndex = 1; speedIndex <=
            OracleObjectSpeedTable.SpeedCount; speedIndex++)
        {
            int speed = speedIndex * 5;
            int fixedMagnitude = speedIndex * 0x20;
            OracleObjectVelocity up = speeds.Get(speed, ObjectAngle.Up);
            OracleObjectVelocity right = speeds.Get(speed, ObjectAngle.Right);
            OracleObjectVelocity down = speeds.Get(speed, ObjectAngle.Down);
            OracleObjectVelocity left = speeds.Get(speed, ObjectAngle.Left);
            FailIf(
                up.YFixed != -fixedMagnitude || up.XFixed != 0 ||
                right.YFixed != 0 || right.XFixed != fixedMagnitude ||
                down.YFixed != fixedMagnitude || down.XFixed != 0 ||
                left.YFixed != 0 || left.XFixed != -fixedMagnitude,
                $"bank3.objectSpeedTable speed ${speed:x2} lost a cardinal " +
                "zero component or signed magnitude.");
        }

        const int pathUpdates = 64;
        const int pathYFixed = -26;
        const int pathXFixed = 17;
        OracleRoomData room = _world.LoadRoom(0, 0x00);
        Vector2? routeOrigin = null;
        for (int y = 16; y < room.Height - 16 && routeOrigin is null; y++)
        for (int x = 16; x < room.Width - 16; x++)
        {
            var candidate = new Vector2(x, y);
            bool routeOpen = true;
            for (int update = 1; update <= pathUpdates; update++)
            {
                Vector2 center = candidate + new Vector2(
                    pathXFixed * update / 256.0f,
                    pathYFixed * update / 256.0f);
                Vector2[] samples =
                [
                    center + new Vector2(-5, -4),
                    center + new Vector2(5, -4),
                    center + new Vector2(-5, 6),
                    center + new Vector2(5, 6)
                ];
                if (samples.Any(sample =>
                    sample.X < 0 || sample.X >= room.Width ||
                    sample.Y < 0 || sample.Y >= room.Height ||
                    room.IsSolid(sample)))
                {
                    routeOpen = false;
                    break;
                }
            }
            if (routeOpen)
            {
                routeOrigin = candidate;
                break;
            }
        }
        FailIf(
            routeOrigin is null,
            "Room 0:00 has no open 64-update SPEED_20 angle `$03 route.");

        var mover = new ValidationMovementCharacter { Position = routeOrigin!.Value };
        var movement = new EnemyTerrainMovement(mover, room);
        for (int update = 0; update < pathUpdates; update++)
        {
            FailIf(
                !movement.MoveAtAngle(0x03, 0x05, allowHoles: true),
                $"The source-vector route stopped on update {update + 1}.");
        }
        Vector2 expected = routeOrigin.Value + new Vector2(
            pathXFixed * pathUpdates / 256.0f,
            pathYFixed * pathUpdates / 256.0f);
        FailIf(
            mover.Position != expected ||
            (mover.Position.X * 256.0f) % 1.0f != 0 ||
            (mover.Position.Y * 256.0f) % 1.0f != 0,
            $"A 64-update non-cardinal enemy path accumulated to " +
            $"{mover.Position}; expected independent signed-8.8 position " +
            $"{expected}.");
        mover.Free();

        GD.Print(
            "Validated all 768 bank3.objectSpeedTable records, 24 signed " +
            "cardinal magnitudes/zero components, seven independent " +
            "non-cardinal source vectors, and a 64-update cumulative enemy path.");
    }

    [Godot.IgnoreMember]
    private void ValidateEnemyBehaviorTables()
    {
        EnemyBehaviorTables tables = EnemyBehaviorTables.For(AgesGameContent.AssetRoot);
        var spikedBeetle = SpikedBeetleBehaviorProfile.For(AgesGameContent.AssetRoot);
        var ghini = GhiniDatabase.For(AgesGameContent.AssetRoot).Behavior;

        static int[] Values(IReadOnlyList<EnemyBehaviorValue> records) =>
            records.Select(static record => record.Value).ToArray();
        static (int A, int B)[] Pairs(
            IReadOnlyList<EnemyBehaviorPair> records) =>
            records.Select(
                static record => (record.First, record.Second)).ToArray();
        static bool ProfileMatches(
            IReadOnlyList<EnemyBehaviorValue> records,
            int[] typed,
            int[] expected) =>
            Values(records).SequenceEqual(expected) &&
            typed.SequenceEqual(expected);

        FailIf(
            !Values(tables.KeeseDecelerationSpeeds).SequenceEqual(
                [30, 20, 10, 10, 5, 5, 5, 5]) ||
            !Values(tables.KeeseDecelerationAnimationMasks).SequenceEqual(
                [0, 0, 1, 1, 3, 3, 7, 0]) ||
            !Values(OctorokDatabase.For(AgesGameContent.AssetRoot).CounterValues).SequenceEqual(
                [30, 45, 60, 75, 45, 60, 75, 90]) ||
            !Values(OctorokDatabase.For(AgesGameContent.AssetRoot).WalkCounterValues).SequenceEqual(
                [25, 33, 41, 49]) ||
            !Values(tables.BoomerangMoblinRouteCounters).SequenceEqual(
                [48, 64, 80, 96]) ||
            !Pairs(EnemyArrowDatabase.For(AgesGameContent.AssetRoot).SpawnOffsets).SequenceEqual(
                [(-8, -5), (2, 8), (8, 5), (2, -8)]) ||
            !Pairs(EnemyArrowDatabase.For(AgesGameContent.AssetRoot).CollisionRadii).SequenceEqual(
                [(6, 3), (3, 6), (6, 3), (3, 6)]) ||
            !Pairs(tables.GiantGhiniChildSpawnOffsets).SequenceEqual(
                [(0, 24), (-24, 0), (0, -24)]) ||
            !Values(tables.PumpkinHeadWalkDurations).SequenceEqual(
                [30, 30, 60, 60, 60, 60, 60, 90,
                 90, 90, 90, 90, 90, 120, 120, 120]) ||
            !Values(tables.PumpkinHeadStompTimers).SequenceEqual(
                [90, 120, 120, 120, 150, 150, 150, 180]) ||
            !Pairs(tables.PumpkinHeadFollowOffsets).SequenceEqual(
                [(0, -16), (1, -16), (0, -17)]) ||
            !Values(tables.PumpkinHeadProjectileAngleOffsets).SequenceEqual(
                [0, -2, 2]) ||
            !Pairs(tables.PumpkinHeadProjectileOriginOffsets).SequenceEqual(
                [(-4, 0), (2, 4), (4, 0), (2, -4)]) ||
            !Values(spikedBeetle.ShakeXOffsets).SequenceEqual(
                [1, -1, -1, 1]) ||
            !Pairs(tables.EnemySwordDamageProfiles).SequenceEqual(
                [(16, 8), (21, 11), (26, 15), (32, 0)]) ||
            !ProfileMatches(
                tables.EnemyKnockback.Sources,
                [
                    tables.EnemyKnockback.NormalSpeedRaw,
                    tables.EnemyKnockback.HighSpeedRaw
                ],
                [80, 120]) ||
            !ProfileMatches(
                tables.EnemyHazards.Sources,
                [
                    tables.EnemyHazards.ProbeY,
                    tables.EnemyHazards.FirstProbeX,
                    tables.EnemyHazards.SecondProbeX,
                    tables.EnemyHazards.FallFrames,
                    tables.EnemyHazards.PullIntervalMask,
                    tables.EnemyHazards.PullSpeedRaw,
                    tables.EnemyHazards.AnimationDecrement
                ],
                [5, -1, 1, 60, 7, 20, 3]) ||
            !ProfileMatches(
                CommonEnemyBehavior.Shared.ProjectileBounce.Sources,
                [
                    CommonEnemyBehavior.Shared.ProjectileBounce.Frames,
                    CommonEnemyBehavior.Shared.ProjectileBounce.Gravity,
                    CommonEnemyBehavior.Shared.ProjectileBounce.SpeedRaw,
                    CommonEnemyBehavior.Shared.ProjectileBounce.InitialSpeedZ
                ],
                [32, 14, 10, -224]) ||
            !ProfileMatches(
                tables.KeeseState.Sources,
                [
                    tables.KeeseState.NormalSpeedRaw,
                    tables.KeeseState.ApproachSpeedRaw,
                    tables.KeeseState.InitialRestFrames,
                    tables.KeeseState.ApproachDistance,
                    tables.KeeseState.TurningInterval,
                    tables.KeeseState.TurningIntervals,
                    tables.KeeseState.MovementCounterBase,
                    tables.KeeseState.MovementCounterMask,
                    tables.KeeseState.DecelerationMoveLimit,
                    tables.KeeseState.DecelerationEnd,
                    tables.KeeseState.RestCounterBase,
                    tables.KeeseState.RestCounterMask,
                    tables.KeeseState.InitialTurnAmount,
                    tables.KeeseState.ReverseTurningMask
                ],
                [30, 40, 32, 49, 12, 12, 192, 63, 104, 127, 32, 127, 2, 3]) ||
            !ProfileMatches(
                ArrowMoblinBehaviorProfile.For(AgesGameContent.AssetRoot).Sources,
                [
                    ArrowMoblinBehaviorProfile.For(AgesGameContent.AssetRoot).SpeedRaw,
                    ArrowMoblinBehaviorProfile.For(AgesGameContent.AssetRoot).MoveCounterBase,
                    ArrowMoblinBehaviorProfile.For(AgesGameContent.AssetRoot).MoveCounterMask,
                    ArrowMoblinBehaviorProfile.For(AgesGameContent.AssetRoot).TurnWait
                ],
                [20, 48, 63, 8]) ||
            !ProfileMatches(
                tables.BabyCucco.Sources,
                [
                    tables.BabyCucco.SpeedRaw,
                    tables.BabyCucco.ProximityDistance,
                    tables.BabyCucco.RandomHopMask,
                    tables.BabyCucco.HopSpeedZ,
                    tables.BabyCucco.HopGravity,
                    tables.BabyCucco.AnimationAngleThreshold
                ],
                [10, 16, 63, -192, 18, 16]) ||
            !ProfileMatches(
                tables.Crow.Sources,
                [
                    tables.Crow.ApproachRadiusY,
                    tables.Crow.ApproachRadiusX,
                    tables.Crow.RisingFrames,
                    tables.Crow.ChargeFrames,
                    tables.Crow.ScreenBottom,
                    tables.Crow.ScreenRight
                ],
                [48, 24, 25, 90, 136, 168]) ||
            !ProfileMatches(
                tables.Gel.Sources,
                [
                    tables.Gel.InitialWaitFrames,
                    tables.Gel.PrepareHopFrames,
                    tables.Gel.InchFrames,
                    tables.Gel.InchSpeedRaw,
                    tables.Gel.HopSpeedRaw,
                    tables.Gel.InitialSpeedZ,
                    tables.Gel.Gravity,
                    tables.Gel.AttachedFrames
                ],
                [16, 48, 8, 10, 40, -512, 40, 120]) ||
            !ProfileMatches(
                tables.Zol.Sources,
                [
                    tables.Zol.WakeDistance,
                    tables.Zol.InitialSpeedZ,
                    tables.Zol.Gravity,
                    tables.Zol.RedInitialWaitFrames,
                    tables.Zol.GreenHopCount,
                    tables.Zol.GreenWaitFrames,
                    tables.Zol.GreenHopSpeedRaw,
                    tables.Zol.HiddenWaitFrames,
                    tables.Zol.RedSlideFrames,
                    tables.Zol.RedSlideSpeedRaw,
                    tables.Zol.RedShakeFrames,
                    tables.Zol.RedHopSpeedRaw,
                    tables.Zol.RedWaitFrames,
                    tables.Zol.SplitDelayFrames,
                    tables.Zol.RedInitialSpeedRaw
                ],
                [40, -512, 40, 24, 4, 48, 30, 40,
                 16, 20, 32, 40, 24, 18, 0x0e]) ||
            !ProfileMatches(
                OctorokDatabase.For(AgesGameContent.AssetRoot).Behavior.Sources,
                [
                    OctorokDatabase.For(AgesGameContent.AssetRoot).Behavior.ShootDelayFrames,
                    OctorokDatabase.For(AgesGameContent.AssetRoot).Behavior.PostShotWaitFrames
                ],
                [16, 32]) ||
            !ProfileMatches(
                tables.Leever.Sources,
                [
                    tables.Leever.ChaseSpeedRaw,
                    tables.Leever.SinkSpeedRaw,
                    tables.Leever.ChaseCounterMask,
                    tables.Leever.ChaseCounterBase,
                    tables.Leever.CardinalRounding,
                    tables.Leever.CardinalMask
                ],
                [20, 5, 56, 112, 4, 24]) ||
            !Values(tables.Leever.UndergroundCounters).SequenceEqual(
                [16, 48, 80, 112]) ||
            !Values(tables.Leever.LinkRelativeOffsets).SequenceEqual(
                [-48, -64, -80, -80, 3, 4, 5, 5,
                  48,  64,  80,  80, -3, -4, -5, -5]) ||
            !ProfileMatches(
                tables.SandCrab.Sources,
                [
                    tables.SandCrab.AngleMask,
                    tables.SandCrab.DurationMask,
                    tables.SandCrab.DurationBase,
                    tables.SandCrab.VerticalSpeedRaw,
                    tables.SandCrab.HorizontalSpeedRaw
                ],
                [24, 48, 48, 10, 40]) ||
            !ProfileMatches(
                tables.BoomerangMoblin.Sources,
                [tables.BoomerangMoblin.SpeedRaw],
                [20]) ||
            !ProfileMatches(
                tables.Rope.Sources,
                [
                    tables.Rope.WanderSpeedRaw,
                    tables.Rope.ChargeSpeedRaw,
                    tables.Rope.CooldownSpeedRaw,
                    tables.Rope.CooldownFrames,
                    tables.Rope.ApproachAxisRadius,
                    tables.Rope.WanderCounterBase,
                    tables.Rope.WanderCounterMask,
                    tables.Rope.FallDelayMask,
                    tables.Rope.InitialFallSpeedZ,
                    tables.Rope.FallScreenOffset,
                    tables.Rope.FallGravity
                ],
                [15, 50, 15, 64, 10, 112, 112, 56, 256, 8, 14]) ||
            !ProfileMatches(
                tables.PolsVoice.Sources,
                [
                    tables.PolsVoice.InitialCounterMask,
                    tables.PolsVoice.InitialCounterAdd,
                    tables.PolsVoice.JumpTypeHighMask,
                    tables.PolsVoice.RandomAngleMask,
                    tables.PolsVoice.NormalInitialSpeedZ,
                    tables.PolsVoice.NormalGravity,
                    tables.PolsVoice.NormalSpeedRaw,
                    tables.PolsVoice.FastInitialSpeedZ,
                    tables.PolsVoice.FastGravity,
                    tables.PolsVoice.FastSpeedRaw,
                    tables.PolsVoice.TargetAngleRounding,
                    tables.PolsVoice.TargetAngleMask,
                    tables.PolsVoice.LandingWaitFrames
                ],
                [63, 1, 15, 28, -296, 12, 20, -384, 12, 30, 2, 28, 32]) ||
            !Values(tables.PolsVoiceCollisionEffects).SequenceEqual(
                [
                    0x02, 0x0f, 0x0f, 0x0f, 0x0c, 0x0d, 0x0d, 0x0e,
                    0x0e, 0x0c, 0x0c, 0x09, 0x0d, 0x0c, 0x0c, 0x25,
                    0x00, 0x00, 0x00, 0x00, 0x00, 0x0d, 0x09, 0x0d,
                    0x0a, 0x0d, 0x20, 0x20, 0x0d, 0x28, 0x29, 0x00
                ]) ||
            !ProfileMatches(
                ghini.Sources,
                [
                    ghini.SpeedRaw,
                    ghini.MoveCounterBase,
                    ghini.MoveCounterMask
                ],
                [20, 48, 127]) ||
            !ProfileMatches(
                tables.Stalfos.Sources,
                [
                    tables.Stalfos.MoveCounterBase,
                    tables.Stalfos.MoveCounterMask,
                    tables.Stalfos.BoneChanceMask,
                    tables.Stalfos.JumpSpeedZ,
                    tables.Stalfos.JumpGravity,
                    tables.Stalfos.JumpSpeedRaw,
                    tables.Stalfos.DodgeDistance
                ],
                [32, 48, 7, -512, 32, 50, 44]) ||
            !ProfileMatches(
                [CommonEnemyBehavior.Shared.HardhatSpeed],
                [CommonEnemyBehavior.Shared.HardhatSpeed.Value],
                [15]) ||
            !ProfileMatches(
                spikedBeetle.Sources,
                [
                    spikedBeetle.WanderSpeedRaw,
                    spikedBeetle.ApproachAxisRadius,
                    spikedBeetle.ChargeInitialSpeedRaw,
                    spikedBeetle.ChargeAccelerationMask,
                    spikedBeetle.ChargeSpeedStepRaw,
                    spikedBeetle.ChargeMaximumSpeedRaw,
                    spikedBeetle.ChargeCounter,
                    spikedBeetle.WallRestFrames,
                    spikedBeetle.FlippedWaitFrames,
                    spikedBeetle.ShakeThreshold,
                    spikedBeetle.Gravity,
                    spikedBeetle.InitialSpeedZ,
                    spikedBeetle.FlippedRecoilSpeedRaw,
                    spikedBeetle.FlipBackSpeedRaw,
                    spikedBeetle.LandingApproachAxisRadius,
                    spikedBeetle.ArmoredInvincibilityFrames
                ],
                [10, 8, 10, 3, 5, 60, 150, 30,
                 180, 60, 24, -384, 35, 30, 16, 28]) ||
            !ProfileMatches(
                tables.ArmoredSwordAttackerKnockback.Sources,
                [
                    tables.ArmoredSwordAttackerKnockback.LowFrames,
                    tables.ArmoredSwordAttackerKnockback.NormalFrames,
                    tables.ArmoredSwordAttackerKnockback.HighFrames
                ],
                [11, 19, 25]) ||
            !ProfileMatches(
                tables.SpinyBeetle.Sources,
                [
                    tables.SpinyBeetle.SpeedRaw,
                    tables.SpinyBeetle.CoveredCollisionRadius,
                    tables.SpinyBeetle.ApproachAxisRadius,
                    tables.SpinyBeetle.ChargeFrames,
                    tables.SpinyBeetle.RestFrames,
                    tables.SpinyBeetle.RevealFrames,
                    tables.SpinyBeetle.ExposedCollisionRadius,
                    tables.SpinyBeetle.WanderCounter,
                    tables.SpinyBeetle.DungeonBushTile,
                    tables.SpinyBeetle.ChargeCoverZ
                ],
                [35, 3, 12, 56, 30, 60, 6, 40, 32, -4]) ||
            !ProfileMatches(
                tables.Wallmaster.Sources,
                [
                    tables.Wallmaster.InitialDelayFrames,
                    tables.Wallmaster.RetryDelayFrames,
                    tables.Wallmaster.SpawnZ,
                    tables.Wallmaster.Gravity,
                    tables.Wallmaster.GroundFrames,
                    tables.Wallmaster.CloseHandCounter,
                    tables.Wallmaster.RisePixelsPerFrame,
                    tables.Wallmaster.ResetDelayFrames,
                    tables.Wallmaster.FlickerBelowZ,
                    tables.Wallmaster.VisibleBelowZ
                ],
                [180, 120, -96, 14, 30, 20, 2, 120, -72, -68]) ||
            !ProfileMatches(
                tables.MoblinBoomerang.Sources,
                [
                    tables.MoblinBoomerang.OutboundFrames,
                    tables.MoblinBoomerang.DecelerationInterval,
                    tables.MoblinBoomerang.InitialSpeedRaw,
                    tables.MoblinBoomerang.SpeedStepRaw,
                    tables.MoblinBoomerang.ReturnMaximumSpeedRaw,
                    tables.MoblinBoomerang.ReturnAccelerationMask,
                    tables.MoblinBoomerang.CollisionRadius,
                    tables.MoblinBoomerang.CatchRadius,
                    tables.MoblinBoomerang.DamageQuarters
                ],
                [45, 6, 80, 5, 75, 3, 2, 4, 2]) ||
            !ProfileMatches(
                tables.PumpkinProjectile.Sources,
                [
                    tables.PumpkinProjectile.DelayFrames,
                    tables.PumpkinProjectile.SpeedRaw,
                    tables.PumpkinProjectile.CollisionRadiusY,
                    tables.PumpkinProjectile.CollisionRadiusX,
                    tables.PumpkinProjectile.DamageQuarters
                ],
                [8, 60, 4, 2, 2]) ||
            !ProfileMatches(
                tables.Spark.Sources,
                [tables.Spark.SpeedRaw],
                [40]) ||
            !ProfileMatches(
                tables.Whisp.Sources,
                [tables.Whisp.SpeedRaw],
                [30]) ||
            !ProfileMatches(
                tables.Thwomp.Sources,
                [
                    tables.Thwomp.ApproachRadius,
                    tables.Thwomp.Gravity,
                    tables.Thwomp.RestFrames,
                    tables.Thwomp.RiseSpeedFixed,
                    tables.Thwomp.CooldownFrames,
                    tables.Thwomp.RidingRadiusX,
                    tables.Thwomp.RidingSlopY
                ],
                [20, 48, 60, 128, 32, 19, 3]) ||
            !ProfileMatches(
                tables.Peahat.Sources,
                [
                    tables.Peahat.AccelerationFrames,
                    tables.Peahat.SlowdownFrames,
                    tables.Peahat.InitialSpeedRaw,
                    tables.Peahat.TopSpeedRaw,
                    tables.Peahat.FlightCounters[0],
                    tables.Peahat.FlightCounters[1],
                    tables.Peahat.FlightCounters[2],
                    tables.Peahat.FlightCounters[3],
                    tables.Peahat.FlightCounters[4],
                    tables.Peahat.FlightCounters[5],
                    tables.Peahat.FlightCounters[6],
                    tables.Peahat.FlightCounters[7]
                ],
                [127, 128, 5, 30, 180, 180, 210, 210, 240, 240, 0, 0]) ||
            !ProfileMatches(
                tables.Weapons.SwordEnemy.Sources,
                [
                    tables.Weapons.SwordEnemy.WanderSpeedRaw,
                    tables.Weapons.SwordEnemy.ChaseSpeedRaw,
                    tables.Weapons.SwordEnemy.ChasePrepareFrames,
                    tables.Weapons.SwordEnemy.ChaseFrames,
                    tables.Weapons.SwordEnemy.ChaseRadius,
                    tables.Weapons.SwordEnemy.RouteCounterBase,
                    tables.Weapons.SwordEnemy.RouteCounterMask,
                    tables.Weapons.SwordEnemy.TowardLinkMask,
                    tables.Weapons.SwordEnemy.TurnIntervalMask,
                    tables.Weapons.SwordEnemy.CooldownFrames[0],
                    tables.Weapons.SwordEnemy.CooldownFrames[1],
                    tables.Weapons.SwordEnemy.CooldownFrames[2]
                ],
                [20, 25, 16, 96, 40, 80, 63, 7, 3, 20, 16, 12]) ||
            !ProfileMatches(
                tables.ColorChangingGel.Sources,
                [
                    tables.ColorChangingGel.WaitFrames,
                    tables.ColorChangingGel.HopDelayFrames,
                    tables.ColorChangingGel.SpeedRaw,
                    tables.ColorChangingGel.InitialSpeedZ,
                    tables.ColorChangingGel.Gravity,
                    tables.ColorChangingGel.ColorDelayFrames
                ],
                [150, 60, 50, -384, 48, 90]) ||
            !tables.KeeseDecelerationSpeeds[0].Source.Contains(
                "keese_updateDeceleration@speeds",
                StringComparison.Ordinal) ||
            !EnemyArrowDatabase.For(AgesGameContent.AssetRoot).SpawnOffsets[0].Source.Contains(
                "partCommon_setPositionOffsetAndRadiusFromAngle@data",
                StringComparison.Ordinal) ||
            !tables.PumpkinHeadStompTimers[0].Source.Contains(
                "chooseRandomStompTimerAndCount@counter2Vals",
                StringComparison.Ordinal) ||
            !tables.EnemySwordDamageProfiles[0].Source.Contains(
                "collisionEffects.s",
                StringComparison.Ordinal) ||
            !tables.Wallmaster.Sources[0].Source.Contains(
                "wallmaster.s",
                StringComparison.Ordinal),
            "The imported enemy behavior tables lost a source value, " +
            "signed component, runtime index order, or source identity.");

        GD.Print(
            "Validated imported enemy behavior rows: source lookup " +
            "streams plus typed collision, recoil, hazard, bounce, speed, " +
            "counter, gravity, bounds, and projectile profiles.");
    }

    [Godot.IgnoreMember]
    private void ValidateEnemyPlacementRules()
    {
        var spawnTiles = new EnemySpawnTileDatabase(AgesGameContent.AssetRoot);
        var normal = new TerrainInfo(
            0x1a, 0x00, TerrainType.Normal,
            HazardType.None);
        var collision10Water = new TerrainInfo(
            0xfc, 0x10, TerrainType.SeaWater,
            HazardType.Water);
        var overworldWhirlpool = new TerrainInfo(
            0xe9, 0x00, TerrainType.Whirlpool,
            HazardType.Water);
        var dungeonException = new TerrainInfo(
            0x44, 0x00, TerrainType.Normal,
            HazardType.None);
        var sidescrollHoleIndex = new TerrainInfo(
            0xf3, 0x00, TerrainType.Normal,
            HazardType.None);
        FailIf(
            spawnTiles.RecordCount != 63 ||
            !spawnTiles.IsValid(0, normal) ||
            spawnTiles.IsValid(0, collision10Water) ||
            spawnTiles.IsValid(0, overworldWhirlpool) ||
            spawnTiles.IsValid(2, dungeonException) ||
            !spawnTiles.IsValid(3, sidescrollHoleIndex),
            "checkTileValidForEnemySpawn did not require collision `$00 or " +
            "select the original exception list by wActiveCollisions.");

        OracleRoomData room1db = _world.LoadRoom(1, 0xdb);
        int validCells = 0;
        int rejectedWaterCells = 0;
        int centerOpenButRejected = 0;
        for (int tileY = 0; tileY < room1db.HeightInTiles; tileY++)
        for (int tileX = 0; tileX < room1db.WidthInTiles; tileX++)
        {
            Vector2 center = new(
                tileX * OracleRoomData.MetatileSize + 8,
                tileY * OracleRoomData.MetatileSize + 8);
            TerrainInfo terrain = room1db.GetTerrainInfo(center);
            bool valid = spawnTiles.IsValid(room1db.ActiveCollisions, terrain);
            if (valid)
                validCells++;
            if (terrain is { Tile: 0xfc, Collision: 0x10 })
            {
                FailIf(valid, "Room 1:db deep water remained valid for random enemies.");
                rejectedWaterCells++;
            }
            if (!room1db.IsSolid(center) && !valid)
                centerOpenButRejected++;
        }
        FailIf(
            validCells != 32 || rejectedWaterCells != 18 ||
            centerOpenButRejected != 19,
            $"Room 1:db enemy-placement pool mismatch: valid={validCells}, " +
            $"water={rejectedWaterCells}, center-open rejected={centerOpenButRejected}.");

        EnemyPlacementContext warp = EnemyPlacementContext.Warp(0x33);
        EnemyPlacementContext scrollUp = EnemyPlacementContext.Scrolling(Vector2I.Up);
        EnemyPlacementContext scrollRight = EnemyPlacementContext.Scrolling(Vector2I.Right);
        EnemyPlacementContext scrollDown = EnemyPlacementContext.Scrolling(Vector2I.Down);
        EnemyPlacementContext scrollLeft = EnemyPlacementContext.Scrolling(Vector2I.Left);
        OracleRoomData largeRoom = _world.LoadRoom(4, 0x39);
        FailIf(
            warp.Allows(room1db, 0x11) || !warp.Allows(room1db, 0x03) ||
            scrollUp.Allows(room1db, 0x59) || !scrollUp.Allows(room1db, 0x49) ||
            scrollRight.Allows(room1db, 0x42) || !scrollRight.Allows(room1db, 0x43) ||
            scrollDown.Allows(room1db, 0x29) || !scrollDown.Allows(room1db, 0x39) ||
            scrollLeft.Allows(room1db, 0x47) || !scrollLeft.Allows(room1db, 0x46) ||
            scrollLeft.Allows(largeRoom, 0x5b) || !scrollLeft.Allows(largeRoom, 0x5a) ||
            EnemyPlacementContext.FromWarpDestination(0xf5).Allows(room1db, 0x59),
            "checkPositionValidForEnemySpawn lost its warp square, incoming " +
            "three-tile edge, or large-room DIR_LEFT `$0b boundary.");

        var validationRoot = new Node { Name = "EnemySpawnTerrainValidation" };
        AddChild(validationRoot);
        var enemies = new EnemyDatabase(AgesGameContent.AssetRoot);
        for (int rngAdvance = 0; rngAdvance <= 24; rngAdvance++)
        {
            var random = new OracleRandom();
            for (int index = 0; index < rngAdvance; index++)
                random.Next();
            using var fixture = RoomEntityValidationFixture.ForRoot(
                validationRoot, new() { Enemies = enemies, Random = random });
            RoomEntityManager manager = fixture.Manager;
            manager.LoadRoom(1, room1db);
            List<OctorokCharacter> octoroks = manager.Entities<OctorokCharacter>();
            FailIf(
                octoroks.Count != 2 || octoroks.Any(octorok =>
                !spawnTiles.IsValid(
                    room1db.ActiveCollisions,
                    room1db.GetTerrainInfo(octorok.Position))),
                $"Room 1:db placed a blue Octorok on ROM-invalid terrain " +
                $"after {rngAdvance} pre-parse RNG calls.");
            manager.Clear();
        }
        RemoveChild(validationRoot);
        validationRoot.Free();

        GD.Print("Validated 63 enemy-unspawnable tile records, whole-metatile collision " +
            "checks, room 1:db's 32-cell land pool / 18 rejected water cells, 25 RNG " +
            "states, warp-distance exclusion, and all scrolling entry boundaries.");
    }

    [Godot.IgnoreMember]
    private void ValidateEnemyObjectPlacementOrder()
    {
        var database = new EnemyDatabase(AgesGameContent.AssetRoot);
        IReadOnlyList<RoomObjectRecord> room5b0 =
            database.GetRoomObjects(5, 0xb0);
        IReadOnlyList<RoomObjectRecord> room5db =
            database.GetRoomObjects(5, 0xdb);
        IReadOnlyList<RoomObjectRecord> room501 =
            database.GetRoomObjects(5, 0x01);
        IReadOnlyList<RoomObjectRecord> room036 =
            database.GetRoomObjects(0, 0x36);
        IReadOnlyList<RoomObjectRecord> room006 =
            database.GetRoomObjects(0, 0x06);
        FailIf(
            database.RoomObjectRecordCount != 1150 ||
            room5b0.Count != 3 ||
            room5b0[0] is not { Order: 0, Kind: RoomObjectKind.FixedEnemy,
                Id: 0x1b, PackedPosition: 0x63 } ||
            room5b0[1] is not { Order: 1, Kind: RoomObjectKind.FixedEnemy,
                Id: 0x34, PackedPosition: 0x75 } ||
            room5b0[2] is not { Order: 2, Kind: RoomObjectKind.RandomEnemy,
                Id: 0x32, Count: 2 } ||
            room5db.Count != 7 ||
            room5db.Take(4).Any(record =>
                record.Kind != RoomObjectKind.ItemDrop || record.Id != 0x59) ||
            room5db[6] is not { Kind: RoomObjectKind.RandomEnemy,
                Id: 0x32, Count: 3 } ||
            room501.Count != 3 ||
            room501[0].Kind != RoomObjectKind.ReservingPart ||
            room501[1].Kind != RoomObjectKind.ReservingPart ||
            room501[2].Kind != RoomObjectKind.RandomEnemy ||
            room036.Count != 2 || room036[0].ConditionMask != 0x01 ||
            room036[1].ConditionMask != 0x01 ||
            room006.Count != 1 || room006[0].Order != 0,
            "The ordered room-object stream lost source order, aliases, conditions, " +
            "unsupported enemies, item drops, or reserving parts.");

        var classificationCounts =
            new Dictionary<EnemyHandlerClassification, int>();
        var classificationInstances =
            new Dictionary<EnemyHandlerClassification, int>();
        var classifiedKeys =
            new HashSet<(int Id, int SubId, EnemyHandlerClassification Classification)>();
        var expectedCombat = new Dictionary<
            (int Id, int SubId),
            int>
        {
            [(0x02, 0x00)] = 0xea,
            [(0x08, 0x00)] = 0x0f,
            [(0x18, 0x00)] = 0x9b,
            [(0x09, 0x00)] = 0x90,
            [(0x09, 0x01)] = 0x90,
            [(0x09, 0x02)] = 0x90,
            [(0x0a, 0x00)] = 0x91,
            [(0x0b, 0x00)] = 0x10,
            [(0x0b, 0x01)] = 0x10,
            [(0x25, 0x00)] = 0xa3,
            [(0x2a, 0x03)] = 0xa6,
            [(0x15, 0x00)] = 0x99,
            [(0x55, 0x00)] = 0xbe,
            [(0x0c, 0x00)] = 0x91,
            [(0x0c, 0x01)] = 0x91,
            [(0x0d, 0x00)] = 0x92,
            [(0x0d, 0x01)] = 0x92,
            [(0x3d, 0x00)] = 0x91,
            [(0x3d, 0x01)] = 0x91,
            [(0x48, 0x00)] = 0xa0,
            [(0x48, 0x01)] = 0xa0,
            [(0x21, 0x00)] = 0xa0,
            [(0x21, 0x01)] = 0xa0,
            [(0x2d, 0x00)] = 0x0f,
            [(0x10, 0x00)] = 0x14,
            [(0x10, 0x01)] = 0x14,
            [(0x0e, 0x01)] = 0x93,
            [(0x0e, 0x00)] = 0x93,
            [(0x1c, 0x00)] = 0x9d,
            [(0x45, 0x00)] = 0x34,
            [(0x12, 0x00)] = 0x96,
            [(0x24, 0x00)] = 0x22,
            [(0x4b, 0x00)] = 0xb7,
            [(0x39, 0x00)] = 0xab,
            [(0x31, 0x02)] = 0x90,
            [(0x13, 0x00)] = 0x97,
            [(0x14, 0x00)] = 0x98,
            [(0x17, 0x02)] = 0x9a,
            [(0x17, 0x00)] = 0x9a,
            [(0x19, 0x00)] = 0x9c,
            [(0x1a, 0x00)] = 0x90,
            [(0x1b, 0x01)] = 0x90,
            [(0x20, 0x00)] = 0x91,
            [(0x20, 0x01)] = 0x91,
            [(0x22, 0x00)] = 0x91,
            [(0x22, 0x01)] = 0x91,
            [(0x23, 0x00)] = 0xa1,
            [(0x28, 0x00)] = 0x25,
            [(0x2f, 0x00)] = 0xa8,
            [(0x30, 0x00)] = 0x91,
            [(0x30, 0x01)] = 0x91,
            [(0x30, 0x02)] = 0x91,
            [(0x3a, 0x00)] = 0x94,
            [(0x3c, 0x00)] = 0xad,
            [(0x35, 0x00)] = 0x25,
            [(0x3c, 0x01)] = 0xad,
            [(0x40, 0x00)] = 0x30,
            [(0x40, 0x01)] = 0x30,
            [(0x40, 0x02)] = 0x30,
            [(0x31, 0x00)] = 0x90,
            [(0x32, 0x00)] = 0x9f,
            [(0x32, 0x01)] = 0x9f,
            [(0x34, 0x00)] = 0x29,
            [(0x34, 0x01)] = 0x29,
            [(0x3e, 0x00)] = 0xd8,
            [(0x41, 0x00)] = 0x31,
            [(0x43, 0x00)] = 0xb3,
            [(0x47, 0x00)] = 0xee,
            [(0x49, 0x00)] = 0x91,
            [(0x49, 0x01)] = 0x91,
            [(0x4a, 0x00)] = 0xb6,
            [(0x4a, 0x01)] = 0xb6,
            [(0x4d, 0x00)] = 0xb8,
            [(0x4e, 0x00)] = 0xb9,
            [(0x4f, 0x00)] = 0xba,
            [(0x52, 0x00)] = 0x3c,
            [(0x52, 0x02)] = 0x3c,
            [(0x54, 0x02)] = 0xda,
            [(0x54, 0x03)] = 0xda,
            [(0x54, 0x04)] = 0xda,
            [(0x54, 0x05)] = 0xda,
            [(0x54, 0x06)] = 0xda,
            [(0x54, 0x07)] = 0xda,
            [(0x54, 0x08)] = 0xda,
            [(0x54, 0x0a)] = 0xda,
            [(0x54, 0x0b)] = 0xda,
            [(0x54, 0x0c)] = 0xda,
            [(0x54, 0x82)] = 0xda,
            [(0x54, 0x83)] = 0xda,
            [(0x54, 0x84)] = 0xda,
            [(0x54, 0x85)] = 0xda,
            [(0x54, 0x86)] = 0xda,
            [(0x54, 0x87)] = 0xda,
            [(0x54, 0x88)] = 0xda,
            [(0x54, 0x89)] = 0xda,
            [(0x54, 0x8a)] = 0xda,
            [(0x54, 0x8b)] = 0xda,
            [(0x54, 0x8c)] = 0xda,
            [(0x7f, 0x00)] = 0xd0
        };
        expectedCombat[(0x0e, 0x05)] = 0x93;
        expectedCombat[(0x17, 0x01)] = 0x9a;
        expectedCombat[(0x1b, 0x00)] = 0x90;
        expectedCombat[(0x1b, 0x03)] = 0x90;
        expectedCombat[(0x41, 0x01)] = 0x31;
        var combatSourceFlags = new HashSet<(int Id, int SubId, int Flags)>();
        int combatSourceRows = 0;
        int ordinaryEnemyPlacements = 0;
        int parameterEnemyPlacements = 0;
        for (int group = 0; group < 6; group++)
        for (int room = 0; room < 0x100; room++)
        {
            foreach (RoomObjectRecord source in
                database.GetRoomObjects(group, room))
            {
                EnemyObjectHandlerResolution resolution =
                    database.EnemyHandlers.Resolve(source);
                if (source.Kind is RoomObjectKind.RandomEnemy or
                    RoomObjectKind.FixedEnemy)
                {
                    ordinaryEnemyPlacements++;
                    EnemyHandlerDescriptor handler =
                        resolution.RequireEnemyHandler(source);
                    classificationCounts[handler.Classification] =
                        classificationCounts.GetValueOrDefault(
                            handler.Classification) + 1;
                    classificationInstances[handler.Classification] =
                        classificationInstances.GetValueOrDefault(
                            handler.Classification) + source.Count;
                    classifiedKeys.Add(
                        (handler.Id, handler.SubId, handler.Classification));
                    if (handler.Classification ==
                            EnemyHandlerClassification.OrderedImplemented &&
                        handler.SupportsCombatSource)
                    {
                        int testKillableIndex = source.Order % 7 + 1;
                        EnemyCombatSourceDescriptor combat =
                            handler.CombatSource(source, testKillableIndex);
                        FailIf(
                            !expectedCombat.TryGetValue(
                                (handler.Id, handler.SubId),
                                out var expected) ||
                            combat.CollisionMode != expected ||
                            combat.ObjectFlags != source.Flags ||
                            combat.CountsAsEnemy !=
                                ((source.Flags & 0x02) == 0) ||
                            combat.CollisionInitiallyEnabled !=
                                ((expected & 0x80) != 0) ||
                            combat.KillableEnemyIndex != testKillableIndex ||
                            combat.Source != source.Source,
                            $"{source.Source} did not retain its typed " +
                            $"combat flags/collision descriptor.");
                        combat.ValidateNativeCollisionData();
                        combatSourceFlags.Add(
                            (handler.Id, handler.SubId, source.Flags));
                        combatSourceRows++;
                    }
                }
                else if (source.Kind == RoomObjectKind.ParameterEnemy)
                {
                    parameterEnemyPlacements++;
                    EnemyHandlerDescriptor handler =
                        resolution.RequireEnemyHandler(source);
                    classifiedKeys.Add(
                        (handler.Id, handler.SubId, handler.Classification));
                    FailIf(
                        resolution.SlotPolicy !=
                            EnemyObjectSlotPolicy.ParameterEnemy ||
                        handler.Classification !=
                            EnemyHandlerClassification.OrderedImplemented ||
                        handler.Handler != EnemyHandlerKind.CheepCheep ||
                        source.Var03 == 0,
                        $"{source.Source} lost its classified parameter-enemy " +
                        "slot policy.");
                }
            }
        }

        EnemyHandlerDescriptor implementedHandler =
            database.EnemyHandlers.ResolveHandler(room5b0[2]);
        EnemyHandlerDescriptor spinyHandler =
            database.EnemyHandlers.ResolveHandler(room5b0[0]);
        RoomObjectRecord dynamicSource = database.GetRoomObjects(0, 0x62)
            .Single(record => record is
            {
                Kind: RoomObjectKind.FixedEnemy,
                Id: 0x20,
                SubId: 0x00
            });
        EnemyHandlerDescriptor dynamicHandler =
            database.EnemyHandlers.ResolveHandler(dynamicSource);
        EnemyCombatSourceDescriptor dynamicCombat =
            dynamicHandler.CombatSource(
                objectFlags: 0,
                killableEnemyIndex: 0,
                source:
                    "scripts/ages/scriptHelper.s:moblin_spawnEnemyHere");
        dynamicCombat.ValidateNativeCollisionData();
        FailIf(
            ordinaryEnemyPlacements != 822 ||
            parameterEnemyPlacements != 12 ||
            classificationCounts.GetValueOrDefault(
                EnemyHandlerClassification.OrderedImplemented) != 822 ||
            classificationCounts.GetValueOrDefault(
                EnemyHandlerClassification.DynamicSpecial) != 0 ||
            classificationCounts.GetValueOrDefault(
                EnemyHandlerClassification.DeliberatelyUnsupported) != 0 ||
            classificationInstances.GetValueOrDefault(
                EnemyHandlerClassification.OrderedImplemented) != 1162 ||
            classificationInstances.GetValueOrDefault(
                EnemyHandlerClassification.DynamicSpecial) != 0 ||
            classificationInstances.GetValueOrDefault(
                EnemyHandlerClassification.DeliberatelyUnsupported) != 0 ||
            classifiedKeys.Count != 124 ||
            classifiedKeys.Count(key =>
                key.Classification ==
                    EnemyHandlerClassification.OrderedImplemented) != 124 ||
            classifiedKeys.Count(key =>
                key.Classification ==
                    EnemyHandlerClassification.DynamicSpecial) != 0 ||
            classifiedKeys.Count(key =>
                key.Classification ==
                    EnemyHandlerClassification.DeliberatelyUnsupported) != 0 ||
            combatSourceRows != 787 ||
            combatSourceFlags.Count != 214 ||
            expectedCombat.Count != 104 ||
            implementedHandler is not
            {
                Id: EnemyId.Keese,
                SubId: 0x00,
                CollisionMode: 0x9f,
                Classification:
                    EnemyHandlerClassification.OrderedImplemented,
                Handler: EnemyHandlerKind.Keese,
                EnemyName: "ENEMY_KEESE",
                Source: "constants/common/enemies.s:ENEMY_KEESE",
                CompletesDungeonEnemyCount: true
            } ||
            dynamicHandler is not
            {
                Id: EnemyId.MaskedMoblin,
                SubId: 0x00,
                CollisionMode: 0x91,
                Classification:
                    EnemyHandlerClassification.OrderedImplemented,
                Handler: EnemyHandlerKind.ArrowMoblin,
                EnemyName: "ENEMY_MASKED_MOBLIN",
                Source: "constants/common/enemies.s:ENEMY_MASKED_MOBLIN",
                CompletesDungeonEnemyCount: true
            } ||
            spinyHandler is not
            {
                Id: EnemyId.SpinyBeetle,
                SubId: 0x01,
                CollisionMode: 0x90,
                Classification:
                    EnemyHandlerClassification.OrderedImplemented,
                Handler: EnemyHandlerKind.SpinyBeetle,
                EnemyName: "ENEMY_SPINY_BEETLE",
                Source: "constants/common/enemies.s:ENEMY_SPINY_BEETLE",
                CompletesDungeonEnemyCount: true
            } ||
            dynamicCombat is not
            {
                Id: EnemyId.MaskedMoblin,
                SubId: 0x00,
                CollisionMode: 0x91,
                ObjectFlags: 0,
                CountsAsEnemy: true,
                CollisionInitiallyEnabled: true,
                AssetRoot: AgesGameContent.AssetRoot
            } ||
            room5b0[0].Source !=
                "objects/ages/enemyData.s:160:group5Mapb0EnemyObjectData: room $5:$b0 object[0] at $4171",
            "The enemy handler registry lost its 822-row implementation " +
            "classification, 787-row/214-flag typed combat descriptors, " +
            "source collision modes, construction dispatch, source " +
            "identity, or dungeon-count completeness contract.");

        var placementRuntime = OracleRuntimeState.CreateInitialized(OracleGame.Ages);
        var wrappedReservations = new EnemyPlacementReservations(placementRuntime);
        for (int position = 0; position < 15; position++)
            wrappedReservations.Add(position);
        FailIf(
            wrappedReservations.Count != 15 || !wrappedReservations.Contains(0x00) ||
            !wrappedReservations.Contains(0x0e),
            "wPlacedEnemyPositions did not retain its first 15 packed positions.");
        wrappedReservations.Add(0x0f);
        FailIf(
            wrappedReservations.Count != 0 || wrappedReservations.Contains(0x00) ||
            wrappedReservations.Contains(0x0f),
            "wEnemyPlacement.numEnemies did not wrap after its 16th reservation.");
        wrappedReservations.Add(0xaa);
        FailIf(
            wrappedReservations.Count != 1 || !wrappedReservations.Contains(0xaa) ||
            wrappedReservations.Contains(0x01),
            "The wrapped placement table did not restart from entry zero.");
        FailIf(placementRuntime.ReadWramByte(0xcec1) != 1 || placementRuntime.ReadWramByte(0xced0) != 0xaa,
            "Placement reservations must use authoritative wEnemyPlacement WRAM.");
        placementRuntime.SetWramByte(0xced0, 0x56);
        FailIf(!wrappedReservations.Contains(0x56) || wrappedReservations.Contains(0xaa),
            "Shared scratch writes must be visible to reservation reads without a mirrored position array.");
        placementRuntime.SetWramByte(0xcec1, 0xf0);
        wrappedReservations.Add(0x78);
        FailIf(placementRuntime.ReadWramByte(AgesWramAddress.wTmpcfc0) != 0x78 || wrappedReservations.Count != 1,
            "A stale count$f0 must write$ced0+$f0=$cfc0 before masking the increment to1.");
        placementRuntime.SetWramByte(0xcedf, 0x99);
        placementRuntime.SetWramByte(0xcee0, 0x42);
        EnemyPlacementReservations.BeginRoomParse(placementRuntime);
        FailIf(Enumerable.Range(0xcec0, 0x20).Any(address => placementRuntime.ReadWramByte(address) != 0) ||
            placementRuntime.ReadWramByte(AgesWramAddress.wTmpcfc0) != 0 || placementRuntime.ReadWramByte(0xcee0) != 0x42,
            "parseObjectData must clear exactly its32-byte scratch block and$cfc0, preserving the following scratch region.");

        var validationRoot = new Node { Name = "EnemyPlacementOrderValidation" };
        AddChild(validationRoot);
        var npcs = new NpcDatabase(AgesGameContent.AssetRoot);
        var itemDrops = new ItemDropDatabase(AgesGameContent.AssetRoot);
        var timePortals = new TimePortalDatabase();

        static int Pack(Vector2 position) =>
            ((int)position.Y & 0xf0) | (((int)position.X >> 4) & 0x0f);

        void ValidateRoom(
            int group,
            int roomId,
            int rngAdvance,
            int expectedKeese,
            int expectedZols,
            params int[] reservedPositions)
        {
            var random = new OracleRandom();
            for (int index = 0; index < rngAdvance; index++)
                random.Next();
            using var fixture = RoomEntityValidationFixture.ForRoot(
                validationRoot, new()
                {
                    Npcs = npcs,
                    Enemies = database,
                    ItemDrops = itemDrops,
                    TimePortals = timePortals,
                    Random = random
                });
            RoomEntityManager manager = fixture.Manager;
            manager.LoadRoom(group, _world.LoadRoom(group, roomId));

            List<KeeseCharacter> keese = manager.Entities<KeeseCharacter>();
            List<ZolCharacter> zols = manager.Entities<ZolCharacter>();
            int[] allPacked = keese.Select(enemy => Pack(enemy.Position))
                .Concat(zols.Select(enemy => Pack(enemy.Position)))
                .ToArray();
            HashSet<int> reserved = reservedPositions.ToHashSet();
            FailIf(
                keese.Count != expectedKeese || zols.Count != expectedZols ||
                allPacked.Distinct().Count() != allPacked.Length ||
                keese.Any(enemy => reserved.Contains(Pack(enemy.Position))),
                $"Room {group:x1}:{roomId:x2} lost ordered placement reservations " +
                $"(Keese={string.Join(',', keese.Select(enemy => $"${Pack(enemy.Position):x2}"))}, " +
                $"Zols={string.Join(',', zols.Select(enemy => $"${Pack(enemy.Position):x2}"))}).");
            manager.Clear();
        }

        // these advances deliberately make the first shuffled candidate collide
        // with a reservation: fixed Zol $43, unsupported enemy $63, and item $1d.
        ValidateRoom(4, 0x9a, 11, 2, 2, 0x39, 0x43);
        ValidateRoom(5, 0xb0, 30, 2, 1, 0x63, 0x75);
        ValidateRoom(5, 0xdb, 16, 3, 2, 0x1d, 0x92, 0x82, 0x83, 0x73, 0x63);

        RemoveChild(validationRoot);
        validationRoot.Free();
        GD.Print("Validated 1,145 clean-US ordered room placement records, mid-stream aliases, " +
            "all 821 fixed/random enemy handler classifications, 12 parameter slots, " +
            "502 typed combat descriptors across 42 handlers / 115 source-flag " +
            "combinations, source collision modes and sword responses, source-aware " +
            "construction/shutter capability, condition masks, 16-entry reservation " +
            "wrapping, and fixed/unsupported/item reservations before random Keese " +
            "in rooms 4:9a, 5:b0, and 5:db.");
    }

    [Godot.IgnoreMember]
    private void ValidateRoom465PolsVoices()
    {
        const double update = 1.0 / 60.0;
        bool originalItemFlag = _saveData.HasRoomFlag(
            4, 0x65, OracleSaveData.RoomFlagItem);
        _saveData.SetRoomFlag(
            4, 0x65, OracleSaveData.RoomFlagItem, value: false);
        var database = new EnemyDatabase(AgesGameContent.AssetRoot);
        List<RoomObjectRecord> placements =
            EnemyPlacements(database, EnemyId.PolsVoice, 0x00);
        List<RoomObjectRecord> roomPlacements =
            RoomEnemyPlacements(database, 4, 0x65, EnemyId.PolsVoice, 0x00);
        ImportedEnemyDefinition definition = database.ImportedEnemy(EnemyId.PolsVoice);
        EnemyHandlerDescriptor handler = database.EnemyHandlers.ResolveHandler(
            roomPlacements[0]);
        FailIf(
            placements.Count != 4 ||
            placements.Sum(source => source.Count) != 4 ||
            roomPlacements.Count != 2 ||
            roomPlacements[0] is not
                { Order: 5, Y: 0x58, X: 0xa0, PackedPosition: 0x5a } ||
            roomPlacements[1] is not
                { Order: 6, Y: 0x68, X: 0x90, PackedPosition: 0x69 } ||
            definition is not
            {
                Id: EnemyId.PolsVoice,
                SubId: 0x00,
                TileBase: 0,
                Palette: 3,
                RadiusY: 6,
                RadiusX: 6,
                DamageQuarters: 2,
                Health: 3,
                Animations.Length: 5
            } ||
            handler is not
            {
                Id: EnemyId.PolsVoice,
                SubId: 0x00,
                CollisionMode: 0xa1,
                Classification:
                    EnemyHandlerClassification.OrderedImplemented,
                Handler: EnemyHandlerKind.PolsVoice,
                EnemyName: "ENEMY_POLS_VOICE",
                CompletesDungeonEnemyCount: true
            },
            "ENEMY_POLS_VOICE $23:$00 lost its four clean-US placements, " +
            "room 4:65 source order/coordinates, or imported combat/visual definition.");

        OracleRoomData room = _world.LoadRoom(4, 0x65);
        var normalRandom = new OracleRandom();
        var normal = new PolsVoiceCharacter();
        normal.Initialize(definition, room, new Vector2(0x50, 0x50), normalRandom);
        normal.UpdateFrame(new Vector2(0x90, 0x50), instrumentPlaying: false);
        FailIf(
            normal.State != PolsVoiceState.Waiting || normal.Counter != 21 ||
            !normal.Visible || normal.AnimationIndex != 1 ||
            normalRandom.Calls != 2,
            "The first Pols Voice update must draw var3d before the $d4 roll selects a 21-update wait.");
        for (int frame = 0; frame < 21; frame++)
        {
            normal.UpdateFrame(
                new Vector2(0x90, 0x50), instrumentPlaying: false);
        }
        FailIf(
            normal.State != PolsVoiceState.Jumping ||
            normal.SpeedZ != -296 || normal.Gravity != 12 ||
            normal.SpeedRaw != 20 || normal.Angle != 0x1c ||
            normal.ZFixed != 0 || normalRandom.Calls != 3,
            "The third RNG result must select the SPEED_80, speedZ -$128 Pols Voice jump at angle $1c.");
        int airborneUpdates = 0;
        while (normal.State == PolsVoiceState.Jumping && airborneUpdates++ < 120)
        {
            normal.UpdateFrame(
                new Vector2(0x90, 0x50), instrumentPlaying: false);
        }
        FailIf(
            normal.State != PolsVoiceState.Waiting ||
            normal.Counter != 32 || normal.AnimationIndex != 1 ||
            airborneUpdates > 120,
            "The normal Pols Voice arc did not land into its exact $20-update wait.");
        normal.Free();

        var rareRandom = new OracleRandom();
        OracleRandomState rareStart = default;
        OracleRandomResult rareInitial = default;
        OracleRandomResult rareJump = default;
        bool foundRareJump = false;
        for (int attempt = 0; attempt < 256 && !foundRareJump; attempt++)
        {
            OracleRandomState candidate = rareRandom.CaptureState();
            rareRandom.Next(); // enemyStandardUpdate.var3d
            OracleRandomResult initial = rareRandom.Next();
            OracleRandomResult jump = rareRandom.Next();
            if ((jump.High & 0x0f) != 0)
                continue;
            rareStart = candidate;
            rareInitial = initial;
            rareJump = jump;
            foundRareJump = true;
        }
        FailIf(!foundRareJump, "No rare Pols Voice jump exists in 256 RNG pairs.");
        rareRandom.RestoreState(rareStart);
        var rare = new PolsVoiceCharacter();
        Vector2 rarePosition = new(0x50, 0x50);
        rare.Initialize(definition, room, rarePosition, rareRandom);
        rare.UpdateFrame(rarePosition + Vector2.Right * 64, instrumentPlaying: false);
        int rareWait = (rareInitial.Value & 0x3f) + 1;
        for (int frame = 0; frame < rareWait; frame++)
        {
            rare.UpdateFrame(
                rarePosition + Vector2.Right * 64,
                instrumentPlaying: false);
        }
        FailIf(
            rare.State != PolsVoiceState.Jumping ||
            (rareJump.High & 0x0f) != 0 ||
            rare.SpeedZ != -384 || rare.Gravity != 12 ||
            rare.SpeedRaw != 30 || rare.Angle != 0x08,
            "A high-byte low-nibble-zero RNG result did not select the rare " +
            "Link-directed SPEED_c0, speedZ -$180 Pols Voice jump.");
        rare.Free();

        LoadValidationRoom(4, 0x65);
        List<PolsVoiceCharacter> live =
            _entities.Entities<PolsVoiceCharacter>();
        FailIf(
            live.Count != 2 || _entities.RoomEnemyCount != 2 ||
            !live.Select(enemy => enemy.Position).ToHashSet().SetEquals(
                [new Vector2(0xa0, 0x58), new Vector2(0x90, 0x68)]) ||
            live.Exists(enemy =>
                enemy.State != PolsVoiceState.Uninitialized || enemy.Visible),
            "Room 4:65 did not construct its two initially hidden Pols Voices " +
            "at `$58,$a0 and `$68,$90 in source order.");
        int roomRandomCalls = _entities.RandomCalls;
        _player.WarpTo(new Vector2(0x20, 0x20), recordSafe: false);
        _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            _entities.RandomCalls != roomRandomCalls + 9 ||
            live.Exists(enemy =>
                enemy.State != PolsVoiceState.Waiting || !enemy.Visible ||
                enemy.Counter is < 1 or > 64),
            "Room 4:65 did not initialize both Pols Voices in ordered enemy " +
            "passes with two shared-RNG calls apiece plus the five preceding ENEMY$59 producers.");

        PolsVoiceCharacter swordTarget = live[0];
        live[1].Position = new Vector2(0x20, 0x70);
        int swordHealth = swordTarget.Health;
        int swordDamageSounds =
            _sound.PlayRequestsFor(SoundId.SndDamageEnemy);
        FailIf(
            !_entities.ApplySwordHit(
                swordTarget.CollisionBounds,
                swordTarget.Position + Vector2.Left * 16,
                damage: 2) ||
            swordTarget.Health != swordHealth ||
            swordTarget.InvincibilityCounter != -16 ||
            swordTarget.KnockbackCounter != 8 ||
            _sound.PlayRequestsFor(SoundId.SndDamageEnemy) !=
                swordDamageSounds,
            "ITEMCOLLISION_L1_SWORD did not apply Pols Voice effect $0c: " +
            "an unharmed 16-update bump with eight recoil updates and no " +
            "enemy-damage sound.");

        EnemyCombatSourceDescriptor combatSource =
            handler.CombatSource(roomPlacements[0], killableEnemyIndex: 1);
        var collisionSpawns = new List<RoomEntitySpawn>();
        int directDamageSounds = 0;
        (PolsVoiceCharacter Enemy, PolsVoiceRoomEntity Adapter) Combatant()
        {
            var enemy = new PolsVoiceCharacter();
            enemy.Initialize(
                definition, room, new Vector2(0x50, 0x50),
                new OracleRandom());
            enemy.UpdateFrame(Vector2.Zero, instrumentPlaying: false);
            return (
                enemy,
                new PolsVoiceRoomEntity(
                    enemy, combatSource, _ => directDamageSounds++));
        }

        var thrown = Combatant();
        FailIf(
            !thrown.Adapter.ApplyItemCollision(
                RoomEntityItemCollision.ThrownObject,
                thrown.Enemy.CollisionBounds,
                thrown.Enemy.Position + Vector2.Left * 16,
                damage: 2,
                collisionSpawns) ||
            thrown.Enemy.Health != 1 ||
            thrown.Enemy.InvincibilityCounter != 21 ||
            thrown.Enemy.KnockbackCounter != 11,
            "ITEMCOLLISION_THROWN_OBJECT effect $09 did not damage a Pols " +
            "Voice with normal recoil.");
        thrown.Enemy.Free();

        var bomb = Combatant();
        FailIf(
            !bomb.Adapter.ApplyItemCollision(
                RoomEntityItemCollision.Bomb,
                bomb.Enemy.CollisionBounds,
                bomb.Enemy.Position,
                damage: 4,
                collisionSpawns) ||
            bomb.Enemy.Health != 0 || !bomb.Enemy.PendingKnockbackDeath ||
            bomb.Enemy.InvincibilityCounter != 26 ||
            bomb.Enemy.KnockbackCounter != 15,
            "ITEMCOLLISION_BOMB effect $0a did not lethally damage a Pols " +
            "Voice with high recoil.");
        bomb.Enemy.Free();

        var expert = Combatant();
        FailIf(
            !expert.Adapter.ApplyExpertPunch(
                expert.Enemy.CollisionBounds,
                expert.Enemy.Position + Vector2.Left * 16,
                damage: 4,
                collisionSpawns) ||
            expert.Enemy.Health != 0 ||
            expert.Enemy.InvincibilityCounter != 21 ||
            expert.Enemy.KnockbackCounter != 11,
            "ITEMCOLLISION_EXPERT_PUNCH effect $09 did not damage a Pols " +
            "Voice with normal recoil.");
        expert.Enemy.Free();

        var beam = Combatant();
        FailIf(
            !beam.Adapter.ApplyItemCollision(
                RoomEntityItemCollision.SwordBeam,
                beam.Enemy.CollisionBounds,
                beam.Enemy.Position + Vector2.Left * 16,
                damage: 2,
                collisionSpawns) ||
            beam.Enemy.Health != 3 ||
            beam.Enemy.InvincibilityCounter != -21 ||
            beam.Enemy.KnockbackCounter != 11,
            "ITEMCOLLISION_SWORD_BEAM effect $0d damaged the Pols Voice " +
            "instead of applying only a normal bump.");
        beam.Enemy.Free();

        foreach ((int seedItem, SeedHitResult expected, int invincibility,
            int knockback) in new[]
            {
                (0x20, SeedHitResult.Activate, 0, 0),
                (0x21, SeedHitResult.Activate, -21, 11),
                (0x24, SeedHitResult.Activate, 0, 0)
            })
        {
            var seedTarget = Combatant();
            SeedHitResult result = seedTarget.Adapter.ApplySeedHit(
                seedTarget.Enemy.CollisionBounds,
                seedTarget.Enemy.Position + Vector2.Left * 16,
                seedItem,
                collisionSpawns);
            FailIf(
                result != expected || seedTarget.Enemy.Health != 3 ||
                seedTarget.Enemy.InvincibilityCounter != invincibility ||
                seedTarget.Enemy.KnockbackCounter != knockback,
                $"ITEM ${seedItem:x2} did not preserve the Pols Voice's " +
                "source non-damaging collision response.");
            seedTarget.Enemy.Free();
        }
        FailIf(
            directDamageSounds != 3,
            "The damaging thrown-object, Bomb, and Expert's Ring paths did " +
            "not each request exactly one SND_DAMAGE_ENEMY.");

        LoadValidationRoom(4, 0x65);
        _player.WarpTo(new Vector2(0x20, 0x20), recordSafe: false);
        _entities.AdvanceEntityFrames(update, _player);
        PolsVoiceCharacter expertTarget =
            _entities.Entities<PolsVoiceCharacter>()[0];
        _entities.Entities<PolsVoiceCharacter>()[1].Position =
            new Vector2(0x20, 0x70);
        FailIf(
            !_entities.ApplySwordHit(
                expertTarget.CollisionBounds,
                expertTarget.Position + Vector2.Left * 16,
                damage: 4,
                knockbackStrength: EnemyKnockbackStrength.High,
                itemCollisionType: ItemCollisionType.ExpertPunch) ||
            expertTarget.Health != 0 ||
            expertTarget.InvincibilityCounter != 21 ||
            expertTarget.KnockbackCounter != 11,
            "The room collision dispatcher did not route Expert's Ring " +
            "ITEMCOLLISION_$0b separately from the non-damaging sword row.");

        LoadValidationRoom(4, 0x65);
        Vector2 mapChestPosition = new(0x88, 0x58);
        var chests = new ChestDatabase(AgesGameContent.AssetRoot);
        FailIf(
            _entities.Entities<EnemyClearChestRoomEntity>() is not
                [{ Position: { X: 0x88, Y: 0x58 } }] ||
            !chests.TryGetRecord(4, 0x65, 0x58, out ChestRecord mapChest) ||
            mapChest.TreasureObject != "TREASURE_OBJECT_MAP_02" ||
            _currentRoom.GetMetatile(mapChestPosition) == 0xf1,
            "Room 4:65 did not import INTERAC_DUNGEON_STUFF $12:$02 at " +
            "$58,$88 with its TREASURE_OBJECT_MAP_02 closed-chest record.");
        // harpFluteParent.s publishes $7e throughout playback. Pols Voice's
        // instrument check becomes reachable only on the release enemy pass.
        EnsureHarpAndSongs();
        _inventory.SetScriptedEquippedItems(equippedB: 0, equippedA: TreasureId.Harp);
        _inventory.SelectHarpSong(1);
        _player.WarpTo(new Vector2(0x20, 0x20), recordSafe: false);
        StepGameplayUpdates(1, Vector2.Zero);
        int harpRandomCalls = _entities.RandomCalls;
        int killSounds =
            _sound.PlayRequestsFor(SoundId.SndKillEnemy);
        int defeats = 0;
        void RecordDefeat() => defeats++;
        _entities.EnemyDefeated += RecordDefeat;
        StepGameplayUpdates(1, Vector2.Zero, ["attack"], ["attack"]);
        FailIf(!_harp.IsPlaying, "Room $4:$65 must start the actual Harp parent.");
        for (int wait = 0; _harp.IsPlaying && wait < 700; wait++)
        {
            FailIf(defeats != 0 || _entities.Entities<PolsVoiceCharacter>().Count != 2,
                "Initialized Pols Voices must remain alive throughout Harp's $7e mask.");
            harpRandomCalls = _entities.RandomCalls;
            StepGameplayUpdates(1, Vector2.Zero, ["attack"], []);
        }
        _entities.EnemyDefeated -= RecordDefeat;
        List<EnemyDeathPuffEffect> puffs =
            _entities.Entities<EnemyDeathPuffEffect>();
        FailIf(
            _harp.IsPlaying || _entities.Entities<PolsVoiceCharacter>().Count != 0 ||
            puffs.Count != 2 ||
            puffs.Exists(puff =>
                puff.EnemyId != 0x23 || puff.ElapsedFrames != 1) ||
            !puffs.Select(puff => puff.Position).ToHashSet().SetEquals(
                [new Vector2(0xa0, 0x58), new Vector2(0x90, 0x68)]) ||
            _entities.RoomEnemyCount != 2 || defeats != 2 ||
            _entities.RandomCalls != harpRandomCalls ||
            _sound.PlayRequestsFor(SoundId.SndKillEnemy) !=
                killSounds + 2,
            "The Harp release pass did not replace both room 4:65 Pols " +
            "Voices with same-update PART_ENEMY_DESTROYED effects while " +
            "retaining the room count through each death animation " +
            $"(pols={_entities.Entities<PolsVoiceCharacter>().Count}, " +
            $"puffs={puffs.Count}, puffFrames=" +
            $"{string.Join(',', puffs.Select(puff => puff.ElapsedFrames))}, " +
            $"roomCount={_entities.RoomEnemyCount}, defeats={defeats}, " +
            $"rng={_entities.RandomCalls - harpRandomCalls}, " +
            $"sounds={_sound.PlayRequestsFor(SoundId.SndKillEnemy) - killSounds}).");

        int deathPuffDuration = puffs[0].DurationFrames;
        for (int frame = 1; frame < deathPuffDuration - 1; frame++)
            _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            _entities.RoomEnemyCount != 2 ||
            _entities.Entities<EnemyDeathPuffEffect>().Count != 2 ||
            _entities.Entities<EnemyClearChestRoomEntity>() is not
                [{ Counter: 0 }] ||
            _currentRoom.GetMetatile(mapChestPosition) == 0xf1,
            "Room 4:65's enemy-clear chest reacted before both " +
            "PART_ENEMY_DESTROYED effects released wNumEnemies.");

        int solveSounds =
            _sound.PlayRequestsFor(SoundId.SndSolvePuzzle);
        int poofSounds = _sound.PlayRequestsFor(SoundId.SndPoof);
        _entities.AdvanceEntityFrames(update, _player);
        FailIf(_entities.RoomEnemyCount!=0 || _entities.Entities<EnemyDeathPuffEffect>().Count!=0,
            "Room 4:65 must release both destruction PART counts before the chest's checknoenemies completes.");
        // checknoenemies yields; sound, puff and wait install on later updates.
        for(int phase=0;phase<3;phase++)_entities.AdvanceEntityFrames(update,_player);
        FailIf(
            _entities.RoomEnemyCount != 0 ||
            _entities.Entities<EnemyDeathPuffEffect>().Count != 0 ||
            _entities.Entities<EnemyClearChestRoomEntity>() is not
                [{ Counter: 30 }] ||
            _entities.Entities<StationaryDebrisEffect>().Count != 1 ||
            _currentRoom.GetMetatile(mapChestPosition) == 0xf1 ||
            _sound.PlayRequestsFor(SoundId.SndSolvePuzzle) !=
                solveSounds + 1 ||
            _sound.PlayRequestsFor(SoundId.SndPoof) != poofSounds + 1,
            "Room 4:65 did not begin the solve/poof and exact 30-update " +
            "enemy-clear chest reveal after wNumEnemies reached zero.");
        for (int frame = 0; frame < 29; frame++)
            _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            _entities.Entities<EnemyClearChestRoomEntity>() is not
                [{ Counter: 1 }] ||
            _currentRoom.GetMetatile(mapChestPosition) == 0xf1,
            "Room 4:65 installed its Dungeon Map chest before wait 30 " +
            "reached zero.");
        _entities.AdvanceEntityFrames(update, _player);
        _entities.AdvanceEntityFrames(update, _player); // incstate yields before scriptend.
        FailIf(
            _entities.Entities<EnemyClearChestRoomEntity>().Count != 0 ||
            _currentRoom.GetMetatile(mapChestPosition) != 0xf1,
            "Room 4:65 did not install chest tile $f1 at $58,$88 and finish " +
            "the following state2/scriptend update.");

        _saveData.SetRoomFlag(
            4, 0x65, OracleSaveData.RoomFlagItem, originalItemFlag);

        GD.Print(
            "Validated all four ENEMY_POLS_VOICE $23:$00 placements, exact " +
            "room 4:65 roster/order, shared-RNG 1-64 waits, normal and rare " +
            "jump arcs, complete collision row (non-damaging sword/beam/seeds " +
            "and damaging Bomb/thrown-object/Expert punch), Harp " +
            "instant-death phase, death-puff enemy-count boundary, and " +
            "30-update Dungeon Map chest reveal.");
    }

    [Godot.IgnoreMember]
    private void ValidateRoom462Moldorms()
    {
        const double update = 1.0 / 60.0;
        var database = new EnemyDatabase(AgesGameContent.AssetRoot);
        List<RoomObjectRecord> placements =
            EnemyPlacements(database, EnemyId.Moldorm, 0x00);
        List<RoomObjectRecord> roomPlacements =
            RoomEnemyPlacements(database, 4, 0x62, EnemyId.Moldorm, 0x00);
        ImportedEnemyDefinition definition = database.ImportedEnemy(EnemyId.Moldorm);
        EnemyHandlerDescriptor handler = database.EnemyHandlers.ResolveHandler(
            roomPlacements[0]);
        FailIf(
            placements.Count != 17 ||
            placements.Sum(source => source.Count) != 23 ||
            roomPlacements is not
            [
                {
                    Order: 0,
                    Kind: RoomObjectKind.RandomEnemy,
                    Flags: 0x40,
                    Count: 2
                }
            ] ||
            definition is not
            {
                Id: EnemyId.Moldorm,
                SubId: 0x00,
                TileBase: 14,
                Palette: 0,
                RadiusY: 6,
                RadiusX: 6,
                DamageQuarters: 2,
                Health: 8,
                Animations.Length: 10
            } ||
            handler is not
            {
                Id: EnemyId.Moldorm,
                SubId: 0x00,
                CollisionMode: 0xba,
                Classification:
                    EnemyHandlerClassification.OrderedImplemented,
                Handler: EnemyHandlerKind.Moldorm,
                EnemyName: "ENEMY_MOLDORM",
                CompletesDungeonEnemyCount: true
            },
            "ENEMY_MOLDORM $4f:$00 lost its 17 clean-US records / 23 " +
            "instances, room 4:62 random pair, multipart visuals, or typed combat definition.");

        OracleRoomData room = _world.LoadRoom(4, 0x62);
        var movementRandom = new OracleRandom();
        var movement = new MoldormCharacter();
        Vector2 start = new(0x78, 0x58);
        movement.Initialize(database.ImportedEnemy(EnemyId.Moldorm, 1), room, start, movementRandom);
        var tail1 = new MoldormTailCharacter();
        var tail2 = new MoldormTailCharacter();
        tail1.Initialize(database.ImportedEnemy(EnemyId.Moldorm, 2), room, start, movementRandom, movement);
        tail2.Initialize(database.ImportedEnemy(EnemyId.Moldorm, 3), room, start, movementRandom, tail1);
        movement.Tail1 = tail1; movement.Tail2 = tail2;
        void StepMoldorm() { movement.UpdateFrame(); tail1.UpdateFrame(); tail2.UpdateFrame(); }
        movement.PrepareForScreenTransition();
        tail1.InitializeState(); tail2.InitializeState();
        StepMoldorm();
        FailIf(
            !movement.Initialized || !movement.Visible ||
            movement.Angle != 4 || movement.AngularSpeed != 2 ||
            movement.TurnCounter != 8 || movement.SpeedRaw != 0x28 ||
            movement.AnimationIndex != 1 || movementRandom.Calls != 4 ||
            movement.Tail1Position != start ||
            movement.Tail2Position != start,
            "Moldorm's three common initializations and head state8 did not consume random $64, install " +
            "SPEED_100 / angle $04 / angular speed +2, and overlap both " +
            "non-colliding tails at the head position.");

        Vector2 firstHeadPosition = default;
        for (int frame = 1; frame <= 7; frame++)
        {
            StepMoldorm();
            if (frame == 1)
                firstHeadPosition = movement.Position;
        }
        FailIf(
            movement.Tail1Position != start ||
            movement.Tail2Position != start ||
            movement.TurnCounter != 1 || movementRandom.Calls != 4,
            "Moldorm tails moved before their source eight-entry displacement buffers matured.");
        StepMoldorm();
        FailIf(
            movement.Angle != 6 || movement.AngularSpeed != 2 ||
            movement.TurnCounter != 8 || movementRandom.Calls != 5 ||
            movement.Tail1Position != firstHeadPosition ||
            movement.Tail2Position != start,
            "Moldorm update 8 did not turn by +2, consume the 1-in-16 " +
            "reversal roll, or replay the head's first displacement into tail 1.");
        for (int frame = 9; frame <= 15; frame++)
            StepMoldorm();
        FailIf(
            movement.Tail2Position != firstHeadPosition,
            "Moldorm tail 2 did not replay tail 1's first delayed displacement on update 15.");
        movement.Free();
        tail1.Free(); tail2.Free();

        EnemyCombatSourceDescriptor combatSource =
            handler.CombatSource(roomPlacements[0], killableEnemyIndex: 1);
        var collisionSpawns = new List<RoomEntitySpawn>();
        int damageSounds = 0;
        (MoldormCharacter Enemy, MoldormRoomEntity Adapter) Combatant()
        {
            var enemy = new MoldormCharacter();
            enemy.Initialize(
                definition, room, new Vector2(0x78, 0x58),
                new OracleRandom());
            enemy.PrepareForScreenTransition();
            return (
                enemy,
                new MoldormRoomEntity(
                    enemy, combatSource, _ => damageSounds++));
        }

        foreach ((RoomEntityItemCollision collision, int expectedInvincibility,
            int expectedKnockback) in new[]
            {
                (RoomEntityItemCollision.ThrownObject, 21, 11),
                (RoomEntityItemCollision.Bomb, 26, 15),
                (RoomEntityItemCollision.SwordBeam, 16, 8)
            })
        {
            var target = Combatant();
            FailIf(
                !target.Adapter.ApplyItemCollision(
                    collision,
                    target.Enemy.CollisionBounds,
                    target.Enemy.Position + Vector2.Left * 16,
                    damage: 2,
                    collisionSpawns) ||
                target.Enemy.Health != 6 ||
                target.Enemy.InvincibilityCounter != expectedInvincibility ||
                target.Enemy.KnockbackCounter != expectedKnockback,
                $"Moldorm {collision} did not apply its imported damaging collision response.");
            target.Enemy.Free();
        }
        var punch = Combatant();
        FailIf(
            !punch.Adapter.ApplyExpertPunch(
                punch.Enemy.CollisionBounds,
                punch.Enemy.Position + Vector2.Left * 16,
                damage: 2,
                collisionSpawns) ||
            punch.Enemy.Health != 6 ||
            punch.Enemy.InvincibilityCounter != 26 ||
            punch.Enemy.KnockbackCounter != 15,
            "Moldorm Expert's Ring collision $0b did not use effect $0a.");
        punch.Enemy.Free();

        foreach ((int seedItem, int health, int invincibility,
            int knockback) in new[]
            {
                (0x20, 8, 0, 0),
                (0x21, 6, 16, 8),
                (0x24, 8, 0, 0)
            })
        {
            var seedTarget = Combatant();
            SeedHitResult result = seedTarget.Adapter.ApplySeedHit(
                seedTarget.Enemy.CollisionBounds,
                seedTarget.Enemy.Position + Vector2.Left * 16,
                seedItem,
                collisionSpawns);
            FailIf(
                result != SeedHitResult.Activate ||
                seedTarget.Enemy.Health != health ||
                seedTarget.Enemy.InvincibilityCounter != invincibility ||
                seedTarget.Enemy.KnockbackCounter != knockback,
                $"Moldorm seed item ${seedItem:x2} did not preserve collision row $3a.");
            seedTarget.Enemy.Free();
        }
        FailIf(
            damageSounds != 5,
            "Moldorm's three direct-item, Expert punch, and Scent Seed " +
            "damage paths did not each request SND_DAMAGE_ENEMY once.");

        _entities.ClearRecentEnemyDefeats();
        LoadValidationRoom(4, 0x62);
        room = _currentRoom;
        Vector2 rightShutter = new(0xe8, 0x58);
        var spawners = _entities.Entities<MoldormSpawnerCharacter>();
        FailIf(
            spawners.Count != 2 || _entities.RoomEnemyCount != 2 ||
            spawners.Any(enemy => enemy.Visible || enemy.State != 0) ||
            spawners.Select(enemy => enemy.Position).Distinct().Count() != 2 ||
            spawners.Any(enemy => room.IsSolid(enemy.Position)) ||
            _entities.Entities<DungeonDoorRoomEntity>() is not
                [{ SubId: 0x09, PackedPosition: 0x5e,
                    EnemyCompletionSupported: true }] ||
            room.GetMetatile(rightShutter) != 0x79 ||
            !room.IsSolid(rightShutter),
            "Room 4:62 did not construct two ordered random Moldorms with " +
            "its supported closed right enemy shutter $1e:$09 at $5e.");
        int initializationRandomCalls = _entities.RandomCalls;
        _player.WarpTo(new Vector2(0x20, 0x20), recordSafe: false);
        _entities.AdvanceEntityFrames(update, _player);
        var live = _entities.Entities<MoldormCharacter>();
        FailIf(
            live.Count != 2 || !live.Select(enemy => enemy.State).SequenceEqual(new[] { 8, 0 }) ||
            _entities.RoomEnemyCount != 6 || _entities.Entities<MoldormTailCharacter>().Count != 4 ||
            _entities.RandomCalls != initializationRandomCalls + 7,
            "Room 4:62 did not initialize its two Moldorm heads in source " +
            "order: the second head reuses earlier slot0 and must wait for the next enemy pass.");
        _entities.AdvanceEntityFrames(update, _player);

        _sound.ClearPlayRequestAudit();
        foreach (MoldormCharacter target in live)
        {
            FailIf(
                !_entities.EntityAdapters<MoldormRoomEntity>().Single(owner => owner.Node == target).ApplySwordHit(
                    target.CollisionBounds, target.Position, 8, EnemyKnockbackStrength.High, new List<RoomEntitySpawn>()),
                "A room 4:62 Moldorm head rejected a lethal high-recoil hit.");
        }
        FailIf(
            live.Any(enemy => !enemy.PendingKnockbackDeath) ||
            _entities.RoomEnemyCount != 6,
            "Room 4:62 released wNumEnemies before both Moldorm heads " +
            "completed lethal recoil and their multipart death path.");

        int deathFrames = 0;
        while (_entities.Entities<MoldormCharacter>().Count != 0 &&
            deathFrames++ < 40)
        {
            _entities.AdvanceEntityFrames(update, _player);
        }
        FailIf(
            deathFrames > 40 ||
            _entities.Entities<EnemyDeathPuffEffect>().Count != 2 ||
            _entities.RoomEnemyCount != 2,
            "Room 4:62 did not replace both defeated Moldorms with counted " +
            "PART_ENEMY_DESTROYED effects after lethal recoil.");
        int puffFrames = 0;
        while (_entities.RoomEnemyCount != 0 && puffFrames++ < 40)
            _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            puffFrames > 40 ||
            _entities.Entities<EnemyDeathPuffEffect>().Count != 0,
            "Room 4:62's Moldorm death puffs did not release the two logical enemy counts.");

        int openFrames = 0;
        while (_entities.Entities<DungeonDoorRoomEntity>().Count != 0 &&
            openFrames++ < 40)
        {
            _entities.AdvanceEntityFrames(update, _player);
        }
        FailIf(
            openFrames > 40 || room.GetMetatile(rightShutter) != 0xa0 ||
            room.IsSolid(rightShutter) ||
            _sound.PlayRequestsFor(SoundId.SndSolvePuzzle) != 1 ||
            _sound.PlayRequestsFor(SoundId.SndDoorClose) != 0,
            "Room 4:62's right shutter did not complete its solve wait and " +
            "six-update opening after both Moldorm death puffs finished " +
            $"(frames={openFrames}, tile=${room.GetMetatile(rightShutter):x2}, " +
            $"solid={room.IsSolid(rightShutter)}, doors=" +
            $"{_entities.Entities<DungeonDoorRoomEntity>().Count}, solve=" +
            $"{_sound.PlayRequestsFor(SoundId.SndSolvePuzzle)}, " +
            $"doorSounds={_sound.PlayRequestsFor(SoundId.SndDoorClose)}).");

        GD.Print(
            "Validated all 17 ENEMY_MOLDORM $4f:$00 records / 23 instances, " +
            "three-segment eight-update following, shared-RNG steering, " +
            "head-only collision row $3a, room 4:62's random pair, counted " +
            "death puffs, and right enemy-shutter completion.");
    }

    [Godot.IgnoreMember]
    private void ValidateHardhatAndSpinyBeetles()
    {
        const double update = 1.0 / 60.0;
        var database = new EnemyDatabase(AgesGameContent.AssetRoot);
        List<RoomObjectRecord> hardhatPlacements =
            EnemyPlacements(database, EnemyId.HardhatBeetle, 0x00);
        List<RoomObjectRecord> spinyPlacements =
            EnemyPlacements(database, EnemyId.SpinyBeetle, 0x01);
        ImportedEnemyDefinition hardhatDefinition =
            database.ImportedEnemy(EnemyId.HardhatBeetle);
        ImportedEnemyDefinition spinyDefinition =
            database.ImportedEnemy(EnemyId.SpinyBeetle, 0x01);
        FailIf(
            hardhatPlacements.Count != 12 ||
            hardhatPlacements.Sum(source => source.Count) != 15 ||
            spinyPlacements.Count != 11 ||
            spinyPlacements.Sum(source => source.Count) != 11 ||
            hardhatDefinition is not
            {
                TileBase: 4,
                Palette: 3,
                RadiusY: 6,
                RadiusX: 6,
                DamageQuarters: 2,
                Health: 4,
                Animations.Length: 1
            } ||
            spinyDefinition is not
            {
                TileBase: 24,
                Palette: 2,
                RadiusY: 6,
                RadiusX: 6,
                DamageQuarters: 2,
                Health: 2,
                Animations.Length: 1
            },
            "The shared Hardhat/Spiny placement counts or imported visual, " +
            "collision, damage, health, and animation definitions changed.");

        static bool Blocks(OracleRoomData room, Vector2I point)
        {
            Vector2 position = point;
            return position.X < 0 || position.X >= room.Width ||
                position.Y < 0 || position.Y >= room.Height ||
                room.IsSolid(position) ||
                room.GetTerrainInfo(position).Hazard == HazardType.Hole;
        }

        static Vector2 FindOpenRightPath(
            OracleRoomData room,
            bool topDown)
        {
            for (int y = 16; y < room.Height - 16; y += 8)
            for (int x = 16; x < room.Width - 24; x += 8)
            {
                Vector2 position = new(x, y);
                if (room.IsSolid(position) ||
                    room.GetTerrainInfo(position).Hazard != HazardType.None)
                {
                    continue;
                }
                EnemyAdjacentWallProbe walls = topDown
                    ? EnemyAdjacentWallResolver.Shared.ProbeTopDown(
                        position, ObjectAngle.Right, point => Blocks(room, point))
                    : EnemyAdjacentWallResolver.Shared.Probe(
                        position, ObjectAngle.Right, point => Blocks(room, point));
                if (walls.Bitset == 0)
                    return position;
            }
            throw new InvalidOperationException(
                "Could not find an open right-facing enemy movement path.");
        }

        LoadValidationRoom(5, 0xb4);
        List<HardhatBeetleCharacter> hardhats =
            _entities.Entities<HardhatBeetleCharacter>();
        HashSet<Vector2> hardhatPositions =
            hardhats.Select(enemy => enemy.Position).ToHashSet();
        FailIf(
            hardhats.Count != 2 ||
            _entities.Entities<KeeseCharacter>().Count != 2 ||
            _entities.RoomEnemyCount != 4 ||
            !hardhatPositions.SetEquals(
                [new Vector2(0x68, 0x38), new Vector2(0x78, 0x18)]),
            "Room 5:b4 did not construct its source roster of two fixed " +
            "Hardhat Beetles at `$38,$68 / `$18,$78 and two random Keese.");

        OracleRoomData hardhatRoom = _currentRoom;
        HardhatBeetleCharacter hardhat = hardhats[0];
        hardhat.Position = FindOpenRightPath(hardhatRoom, topDown: false);
        hardhats[1].Position =
            new Vector2(hardhatRoom.Width - 16, hardhatRoom.Height - 16);
        for (int index = 0;
            index < _entities.Entities<KeeseCharacter>().Count;
            index++)
        {
            _entities.Entities<KeeseCharacter>()[index].Position =
                new Vector2(hardhatRoom.Width - 24 - index * 8, 24);
        }
        _player.WarpTo(
            hardhat.Position + Vector2.Right * 32,
            recordSafe: false);
        Vector2 hardhatStart = hardhat.Position;
        _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            !hardhat.Initialized || hardhat.Position != hardhatStart,
            "ENEMY_HARDHAT_BEETLE did not retain its source initialization " +
            "update before movement.");
        _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            hardhat.Angle != 0x08 ||
            !Mathf.IsEqualApprox(
                hardhat.Position.X, hardhatStart.X + 0.375f) ||
            !Mathf.IsEqualApprox(hardhat.Position.Y, hardhatStart.Y),
            "ENEMY_HARDHAT_BEETLE did not track Link and move right at " +
            "SPEED_60 through the common no-hole wall resolver.");

        int hardhatHealth = hardhat.Health;
        int hardhatDamageSounds =
            _sound.PlayRequestsFor(SoundId.SndDamageEnemy);
        _entities.ApplySwordHit(
            hardhat.CollisionBounds.Grow(0.25f),
            hardhat.Position + Vector2.Left * 16);
        FailIf(hardhat.NativeHitPending || hardhat.InvincibilityCounter != 0,
            "The Hardhat sword bump must wait for the post-object collision pass.");
        _entities.ResolvePostObjectCollisions(_player);
        FailIf(
            !hardhat.NativeHitPending ||
            hardhat.Health != hardhatHealth ||
            hardhat.InvincibilityCounter != -21 ||
            hardhat.KnockbackCounter != 11 ||
            _entities.RoomEnemyCount != 4 ||
            _sound.PlayRequestsFor(SoundId.SndDamageEnemy) !=
                hardhatDamageSounds,
            "The Hardhat Beetle's ordinary sword collision did not preserve " +
            "health, apply 21-update invincibility / 11-update recoil, and " +
            "suppress generic enemy-hit audio.");

        CheckHardhatThrownPotResponse(_entities, _player, hardhats[1]);

        LoadValidationRoom(5, 0xb5);
        SpinyBeetleCharacter spiny =
            _entities.Entities<SpinyBeetleCharacter>().Single();
        FailIf(
            _entities.Entities<ZolCharacter>().Count != 1 ||
            _entities.Entities<KeeseCharacter>().Count != 3 ||
            _entities.RoomEnemyCount != 5 ||
            spiny.Position != new Vector2(0xd8, 0x98) ||
            spiny.State != SpinyBeetleState.Uninitialized ||
            spiny.ParentVisible ||
            !spiny.CoverProtects ||
            _entities.Entities<SpinyBeetleCoverCharacter>().Count != 0 ||
            spiny.CoverTextureHash != OracleGraphicsCache.PixelHash(
                _currentRoom.BuildMimickedMetatileTexture(0x20).GetImage()),
            "Room 5:b5 did not construct its hidden Spiny Beetle under an " +
            "exact mimicked dungeon-bush `$20, red Zol, and three Keese.");

        _player.WarpTo(new Vector2(-100, -100), recordSafe: false);
        _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            spiny.State != SpinyBeetleState.CoveredWaiting ||
            spiny.ParentVisible || !spiny.CoverProtects,
            "The covered Spiny Beetle did not enter hidden wait state 8.");

        spiny.Position = FindOpenRightPath(_currentRoom, topDown: true);
        _player.WarpTo(
            spiny.Position + Vector2.Right * 32,
            recordSafe: false);
        _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            spiny.State != SpinyBeetleState.CoveredCharging ||
            spiny.Counter1 != 56 ||
            spiny.Angle != 0x08 ||
            !spiny.ParentVisible ||
            _entities.Entities<SpinyBeetleCoverCharacter>().Single().ZHigh != -4,
            "The covered Spiny Beetle did not begin its source-aligned " +
            "56-update cardinal charge with the bush four pixels high.");
        Vector2 spinyChargeStart = spiny.Position;
        _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            spiny.Counter1 != 55 ||
            !Mathf.IsEqualApprox(
                spiny.Position.X, spinyChargeStart.X + 0.875f) ||
            !Mathf.IsEqualApprox(spiny.Position.Y, spinyChargeStart.Y),
            "The covered Spiny Beetle charge did not pre-decrement its " +
            "counter and move at SPEED_e0.");

        LoadValidationRoom(5, 0xb5);
        spiny = _entities.Entities<SpinyBeetleCharacter>().Single();
        foreach (KeeseCharacter keese in
            _entities.Entities<KeeseCharacter>())
        {
            keese.Position = new Vector2(24, 24);
        }
        _entities.Entities<ZolCharacter>().Single().Position =
            new Vector2(48, 24);
        _player.WarpTo(new Vector2(-100, -100), recordSafe: false);
        _entities.AdvanceEntityFrames(update, _player);
        int spinyHealth = spiny.Health;
        int spinyDamageSounds =
            _sound.PlayRequestsFor(SoundId.SndDamageEnemy);
        int spinyCutSounds =
            _sound.PlayRequestsFor(SoundId.SndCutGrass);
        // the outer three pixels belong only to the independently collidable bush.
        var bush = _entities.Entities<SpinyBeetleCoverCharacter>().Single();
        _entities.ApplySwordHit(new Rect2(bush.Position + new Vector2(4, -6), new Vector2(12, 12)),
            bush.Position + Vector2.Right * 10);
        _entities.ResolvePostObjectCollisions(_player);
        _entities.AdvanceEntityFrames(update, _player);
        FailIf(!spiny.CoverProtects || bush.Health != 0 || bush.IsDead,
            "The dungeon bush must complete JUST_HIT before its destruction pass.");
        _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            spiny.Health != spinyHealth ||
            spiny.CoverProtects ||
            _entities.Entities<SpinyBeetleCoverCharacter>().Count != 0 ||
            !spiny.ParentVisible ||
            spiny.KnockbackCounter != 0 ||
            _entities.Entities<GrassDebrisEffect>().Count != 1 ||
            _sound.PlayRequestsFor(SoundId.SndDamageEnemy) !=
                spinyDamageSounds,
            "Cutting the Spiny Beetle's protective bush damaged/recoiled the " +
            "parent, omitted grass debris, or requested enemy-hit audio.");

        _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            spiny.State != SpinyBeetleState.ExposedWaiting ||
            spiny.Counter1 != 60 ||
            spiny.CollisionBounds.Size != new Vector2(12, 12) ||
            _sound.PlayRequestsFor(SoundId.SndCutGrass) !=
                spinyCutSounds + 1,
            "The uncovered Spiny Beetle did not enter its visible " +
            "60-update reveal wait with radius 6 and one cut-grass sound.");

        for (int frame = 0; frame < 60; frame++)
            spiny.UpdateFrame(_player);
        FailIf(
            spiny.State != SpinyBeetleState.ExposedWandering ||
            spiny.Counter1 != 1,
            "The exposed Spiny Beetle did not retain all 60 reveal updates " +
            "before entering state B with counter 1.");
        int randomCalls = _entities.RandomCalls;
        spiny.UpdateFrame(_player);
        FailIf(
            spiny.State != SpinyBeetleState.ExposedWandering ||
            spiny.Counter1 != 40 ||
            (spiny.Angle & 0x03) != 0 ||
            _entities.RandomCalls != randomCalls + 1,
            "The exposed Spiny Beetle did not select one shared-RNG " +
            "cardinal angle and a 40-update wander counter.");

        LoadValidationRoom(5, 0xb5);
        spiny = _entities.Entities<SpinyBeetleCharacter>().Single();
        spiny.Position = FindOpenRightPath(_currentRoom, topDown: true);
        foreach (KeeseCharacter keese in
            _entities.Entities<KeeseCharacter>())
        {
            keese.Position = new Vector2(200, 136);
        }
        _entities.Entities<ZolCharacter>().Single().Position =
            new Vector2(168, 136);
        _player.WarpTo(new Vector2(-100, -100), recordSafe: false);
        _entities.AdvanceEntityFrames(update, _player);
        SeedRecord emberRecord = SeedSatchelDatabase.For(AgesGameContent.AssetRoot).Ember;
        var muzzle = spiny.Position + Vector2.Right * (emberRecord.CollisionRadiusX + 4);
        var shooter = SeedShooterRecord.Load(AgesGameContent.AssetRoot);
        var emberShot = _entities.Spawn<EmberSeedEffect>(new EmberSeedSpawn(
            muzzle - shooter.Offsets[0], Vector2I.Up, emberRecord, 5, SeedLaunchKind.Shooter));
        _entities.AdvanceEntityFrames(update, _player);
        _entities.ResolvePostObjectCollisions(_player);
        FailIf(!emberShot.HasPendingNativeCollision,
            $"Ember shot at {emberShot.Position} missed the edge of the bush at {spiny.Position}.");
        _entities.AdvanceEntityFrames(update, _player);
        var bushFlame = _entities.Entities<BurningEnemyPart>().Single();
        FailIf(
            bushFlame.Counter != 58 ||
            !spiny.CoverProtects ||
            spiny.State != SpinyBeetleState.CoveredWaiting,
            "An Ember Seed did not attach its 59-update burning part to " +
            "the Spiny Beetle's protective bush.");
        _player.WarpTo(
            spiny.Position + Vector2.Right * 32,
            recordSafe: false);
        _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            bushFlame.Counter != 57 ||
            spiny.State != SpinyBeetleState.CoveredCharging ||
            !spiny.CoverProtects,
            "Burning the child bush incorrectly froze the Spiny Beetle parent.");
        _player.WarpTo(new Vector2(-100, -100), recordSafe: false);
        for (int frame = 0; frame < 56; frame++)
            _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            bushFlame.Counter != 1 || !spiny.CoverProtects,
            "The burning dungeon bush ended before source counter 1.");
        int emberHealth = spiny.Health;
        _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            _entities.Entities<BurningEnemyPart>().Count != 0 || !spiny.CoverProtects,
            "The flame must release the bush before the next enemy pass.");
        _entities.AdvanceEntityFrames(update, _player);
        FailIf(spiny.CoverProtects || _entities.Entities<SpinyBeetleCoverCharacter>().Count != 0 ||
            spiny.Health != emberHealth ||
            _entities.Entities<GrassDebrisEffect>().Count != 1,
            "The completed Ember burn must remove only the bush and create grass debris.");
        _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            spiny.State != SpinyBeetleState.ExposedWaiting ||
            spiny.Counter1 != 60,
            "The parent must start its 60-update wait on the following enemy pass.");

        LoadValidationRoom(5, 0xb5);
        spiny = _entities.Entities<SpinyBeetleCharacter>().Single();
        spiny.Position = FindOpenRightPath(_currentRoom, topDown: true);
        foreach (KeeseCharacter keese in
            _entities.Entities<KeeseCharacter>())
        {
            keese.Position = new Vector2(200, 136);
        }
        _entities.Entities<ZolCharacter>().Single().Position =
            new Vector2(168, 136);
        _player.WarpTo(new Vector2(-100, -100), recordSafe: false);
        _entities.AdvanceEntityFrames(update, _player);
        _player.WarpTo(
            spiny.Position - Vector2.Right * 6,
            recordSafe: false);
        _player.Face(Vector2I.Right);
        bush = _entities.Entities<SpinyBeetleCoverCharacter>().Single();
        FailIf(_entities.TryUseBracelet(_player, Vector2I.Zero),
            "State 0 must not publish the bush to the grabbable object buffer.");
        _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            !_entities.TryUseBracelet(_player, Vector2I.Zero) ||
            !bush.Held || !spiny.CoverProtects || !_player.IsCarryingObject,
            "The Bracelet must grab the bush before its first held slot visit.");
        _entities.AdvanceEntityFrames(update, _player);
        FailIf(spiny.CoverProtects || !spiny.ParentVisible || spiny.State == SpinyBeetleState.ExposedWaiting,
            "The held bush must reveal the parent after its covered update.");
        _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            spiny.State != SpinyBeetleState.ExposedWaiting ||
            spiny.Counter1 != 60 ||
            !_entities.TryUseBracelet(_player, Vector2I.Zero) ||
            bush.Held || !bush.Thrown ||
            bush.ThrowDirection != Vector2I.Zero ||
            _player.IsCarryingObject,
            "The lifted Spiny cover did not reveal the parent or enter its " +
            "angle-$ff in-place drop state.");
        _player.WarpTo(new Vector2(-100, -100), recordSafe: false);
        int thrownUpdates = 0;
        while (_entities.Entities<SpinyBeetleCoverCharacter>().Count != 0 && thrownUpdates++ < 120)
            _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            _entities.Entities<SpinyBeetleCoverCharacter>().Count != 0 ||
            thrownUpdates > 120 ||
            _entities.Entities<GrassDebrisEffect>().Count != 1,
            "The thrown Spiny cover did not follow its imported weight-0 " +
            "arc and break into grass debris on landing.");

        _player.RefillHealth();
        GD.Print(
            "Validated 12 ENEMY_HARDHAT_BEETLE records / 15 instances, " +
            "11 covered ENEMY_SPINY_BEETLE records, exact room 5:b4 and " +
            "5:b5 rosters, imported visuals, SPEED_60/e0 movement, Hardhat " +
            "sword bump, dungeon-bush sword/Ember/Bracelet paths, 56-update " +
            "charge, 60-update reveal, and shared-RNG 40-update exposed wander.");
    }

    private void CheckSpikedBeetleScroll()
    {
        // stage the northward handoff. Compare the three existing fixed slots
        // before any active-room movement can hide a misplaced random draw.
        LoadValidationRoom(4, 0x46);
        _entities.Clear();
        var destination = _world.LoadRoom(4, 0x44);
        var native = SharedNativeEnemyReference(_rooms, _player, EnemyId.SpikedBeetle);
        native.BeginScroll();
        native.CopyRoom(destination);
        native[0xcc05] = 2; // enable ordinary object pointers.
        native[0xcc30] = (byte)destination.Id;
        native.ParseObjectAddress(NativeObjectStreamDatabase.For(_rooms.AssetRoot).Root(4, destination.Id));
        _entities.BeginScreenTransition(4, destination, Vector2.Up * destination.Height, _player);
        var incoming = _entities.EnemySlots.OccupiedSlots().Where(slot => slot.Entity.Node is SpikedBeetleCharacter).ToArray();
        FailIf(incoming.Length != 3 || incoming.Any(slot => !((SpikedBeetleCharacter)slot.Entity.Node).InitializationPending),
            "Ages $4:44 must defer the three beetles' initialization until the first scroll update.");
        var seed = _entities.Random.CaptureState();
        native[0xff94] = seed.Rng1;
        native[0xff95] = seed.Rng2;
        int calls = native.RandomCalls;
        for (int tick = 1; tick <= 3; tick++)
        {
            _entities.AdvanceEntityFrames(FixedUpdateClock.UpdateDelta, _player);
            native.AdvanceEnemies(_entities.FrameCounter);
            var rng = _entities.Random.CaptureState();
            FailIf(native.RandomCalls - calls != 2 * incoming.Length || rng.Calls - seed.Calls != native.RandomCalls - calls ||
                rng.Rng1 != native[0xff94] || rng.Rng2 != native[0xff95],
                $"Ages $4:44 scroll update {tick}: RNG draws {rng.Calls - seed.Calls}/{native.RandomCalls - calls}.");
            foreach (var (entity, index) in incoming)
            {
                var beetle = (SpikedBeetleCharacter)entity.Node;
                int at = 0xd080 + index * 0x100;
                FailIf(native[at + 1] != EnemyId.SpikedBeetle || !beetle.Visible || (int)beetle.State != native[at + 4] ||
                    beetle.Counter1 != native[at + 6] || beetle.Angle != native[at + 9],
                    $"Ages $4:44 scroll update {tick}: beetle slot ${index:x2} differs from its native preload.");
            }
        }
        _entities.FinishScreenTransition();
    }

    [Godot.IgnoreMember]
    private void ValidateSpikedBeetles()
    {
        const double update = 1.0 / 60.0;

        static Vector2 FindChargePath(OracleRoomData room)
        {
            for (int y = 16; y < room.Height - 16; y += 4)
            for (int x = 16; x < room.Width - 40; x += 4)
            {
                var probe = new ValidationMovementCharacter { Position = new Vector2(x, y) };
                var movement = new EnemyTerrainMovement(probe, room);
                int counter = 150;
                int speed = 10;
                bool open = true;
                for (int frame = 0; frame < 38; frame++)
                {
                    counter = (counter - 1) & 0xff;
                    if ((counter & 3) == 0 && speed < 60)
                        speed += 5;
                    Vector2 before = probe.Position;
                    if (!movement.MoveUsingAdjacentWalls(
                        ObjectAngle.Right,
                        speed,
                        allowHoles: false,
                        topDown: false) ||
                        !Mathf.IsEqualApprox(probe.Position.Y, before.Y) ||
                        probe.Position.X <= before.X)
                    {
                        open = false;
                        break;
                    }
                }
                probe.Free();
                if (open)
                    return new Vector2(x, y);
            }
            throw new InvalidOperationException(
                "Room 4:44 has no open 38-update Spiked Beetle charge path.");
        }

        OracleRandomState randomSnapshot = _random.CaptureState();
        var database = new EnemyDatabase(AgesGameContent.AssetRoot);
        List<RoomObjectRecord> placements =
            EnemyPlacements(database, EnemyId.SpikedBeetle, 0x00);
        ImportedEnemyDefinition definition =
            database.ImportedEnemy(EnemyId.SpikedBeetle, 0x00);
        FailIf(
            placements.Count != 6 ||
            placements.Sum(source => source.Count) != 6 ||
            placements.Count(source =>
                source.Group == 4 && source.Room == 0x44 &&
                source.Flags == 0x01) != 3 ||
            placements.Count(source =>
                source.Group == 4 && source.Room == 0xc6 &&
                source.Flags == 0x00) != 3 ||
            definition is not
            {
                TileBase: 8,
                Palette: 1,
                RadiusY: 6,
                RadiusX: 6,
                DamageQuarters: 2,
                Health: 2,
                Animations.Length: 2
            },
            "ENEMY_SPIKED_BEETLE lost one of its six fixed placements or " +
            "its imported visual, collision, damage, health, or animation data.");

        CheckSpikedBeetleScroll();
        LoadValidationRoom(4, 0x44);
        List<SpikedBeetleCharacter> beetles =
            _entities.Entities<SpikedBeetleCharacter>();
        FailIf(
            beetles.Count != 3 ||
            _entities.RoomEnemyCount != 3 ||
            !beetles.Select(enemy => enemy.Position).ToHashSet().SetEquals(
                [
                    new Vector2(0x58, 0x38),
                    new Vector2(0x78, 0x38),
                    new Vector2(0x98, 0x38)
                ]) ||
            beetles.Any(enemy =>
                enemy.State != SpikedBeetleState.Uninitialized ||
                enemy.AnimationIndex != 0),
            "Room 4:44 did not construct its three fixed Spiked Beetles at " +
            "the source `$35/$37/$39 positions with animation 0.");

        _player.WarpTo(new Vector2(-100, -100), recordSafe: false);
        int initializationRandomCalls = _entities.RandomCalls;
        _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            beetles.Any(enemy =>
                enemy.State != SpikedBeetleState.Wandering ||
                enemy.Speed != 10 ||
                (enemy.Angle & 0x07) != 0 ||
                enemy.Counter1 is not (0x30 or 0x40 or 0x50 or 0x60)) ||
            _entities.RandomCalls != initializationRandomCalls + 2 * beetles.Count,
            "Each room 4:44 Spiked Beetle must draw once for var3d and once for angle and counter.");

        SpikedBeetleCharacter armored = beetles[0];
        int armoredHealth = armored.Health;
        FailIf(
            armored.ArmoredAttackerKnockbackFrames(
                EnemyKnockbackStrength.Low) != 11 ||
            armored.ArmoredAttackerKnockbackFrames(
                EnemyKnockbackStrength.Normal) != 19 ||
            armored.ArmoredAttackerKnockbackFrames(
                EnemyKnockbackStrength.High) != 25,
            "COLLISIONEFFECT_$15-$17 lost the imported LINKDMG_$10/$14/$18 " +
            "attacker recoil mapping.");
        _entities.ApplyThrownObjectHit(
            armored.CollisionBounds.Grow(0.25f),
            itemZ: 0,
            collisionZRadius: 7,
            damage: 4);
        FailIf(
            armored.Health != armoredHealth ||
            armored.InvincibilityCounter != 0 ||
            armored.KnockbackCounter != 0,
            "Normal-mode ITEMCOLLISION_THROWN_OBJECT did not preserve the " +
            "source effect `$1c` no-damage/no-recoil response.");

        Vector2 recoilPath = FindChargePath(_currentRoom);
        _player.WarpTo(
            recoilPath + Vector2.Right * 16,
            recordSafe: false);
        armored.Position = recoilPath + Vector2.Right * 32;
        _player.StartSwordAttackForValidation(Vector2.Right);
        int expectedAttackerKnockback =
            armored.ArmoredAttackerKnockbackFrames(
                _player.SwordKnockbackStrength);
        Vector2 swordItemPosition =
            armored.Position + Vector2.Left * 4;
        var armoredSwordHitbox = new Rect2(
            swordItemPosition - Vector2.One,
            Vector2.One * 2);
        Vector2 expectedClinkPosition =
            armored.Position + Vector2.Left * 2;
        int clinkSounds =
            _sound.PlayRequestsFor(SoundId.SndClink);
        int armoredBombLandSounds =
            _sound.PlayRequestsFor(SoundId.SndBombLand);
        FailIf(_combat.ApplySwordHit(_player, armoredSwordHitbox) ||
            armored.InvincibilityCounter != 0,
            "The native shell collision must wait for the post-object pass.");
        _entities.ResolvePostObjectCollisions(_player);
        FailIf(
            armored.Health != armoredHealth ||
            armored.InvincibilityCounter != -28 ||
            armored.KnockbackCounter != 0 ||
            _entities.RoomEnemyCount != 3 ||
            _sound.PlayRequestsFor(SoundId.SndClink) !=
                clinkSounds + 1 ||
            _sound.PlayRequestsFor(SoundId.SndBombLand) !=
                armoredBombLandSounds + 1 ||
            _player.KnockbackFrames != 0,
            "The normal Spiked Beetle shell did not preserve health, request " +
            "both collision sounds, queue attack-side recoil, and apply " +
            "ENEMYDMG_$34's 28-update negative invincibility.");
        ClinkEffect? armoredClink =
            _entities.Entities<ClinkEffect>().SingleOrDefault();
        FailIf(
            armoredClink is null ||
            armoredClink.Position != expectedClinkPosition ||
            armoredClink.Flickers ||
            armoredClink.DurationFrames != 10 ||
            armoredClink.AnimationFrame != 0 ||
            !armoredClink.EffectVisible ||
            armoredClink.IsPhysicsProcessing(),
            "COLLISIONEFFECT_$15-$17 did not allocate non-flickering " +
            "INTERAC_CLINK at the enemy/sword-item midpoint under the room " +
            "manager's sole fixed-update ownership.");

        Vector2 recoilStart = _player.PrecisePosition;
        _player.AdvanceApplicationUpdate();
        FailIf(
            _player.KnockbackFrames != expectedAttackerKnockback ||
            _player.PrecisePosition != recoilStart,
            "ITEM_SWORD did not transfer its imported LINKDMG recoil counter " +
            "to Link one item update after armored contact.");
        _player.AdvanceApplicationUpdate();
        FailIf(
            _player.KnockbackFrames != expectedAttackerKnockback - 1 ||
            !_player.IsAttacking ||
            !Mathf.IsEqualApprox(
                _player.PrecisePosition.X,
                recoilStart.X - 1.25f) ||
            !Mathf.IsEqualApprox(
                _player.PrecisePosition.Y,
                recoilStart.Y),
            "Link did not begin the source-angle armored sword recoil while " +
            "preserving the active sword on the physics update after " +
            "ITEM_SWORD transferred it.");

        _player.WarpTo(new Vector2(-100, -100), recordSafe: false);
        for (int frame = 1; frame < armoredClink.DurationFrames; frame++)
        {
            _entities.AdvanceEntityFrames(update, _player);
            FailIf(
                _entities.Entities<ClinkEffect>().Count != 1,
                "Room-entity INTERAC_CLINK ended before its tenth update.");
        }
        _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            _entities.Entities<ClinkEffect>().Count != 0,
            "Room-entity INTERAC_CLINK did not finish and free exactly once " +
            "on its tenth update.");

        LoadValidationRoom(4, 0x44);
        beetles = _entities.Entities<SpikedBeetleCharacter>();
        _player.WarpTo(new Vector2(-100, -100), recordSafe: false);
        _entities.AdvanceEntityFrames(update, _player);
        SpikedBeetleCharacter flipped = beetles[0];
        Vector2 flipStart = flipped.Position;
        int bombLandSounds =
            _sound.PlayRequestsFor(SoundId.SndBombLand);
        var flipTarget = _entities.EntityAdapters<SpikedBeetleRoomEntity>().Single(actor => actor.Node == flipped);
        FailIf(
            !flipTarget.ApplyNativeShovelCollision(
                flipped.CollisionBounds.Grow(0.25f),
                flipped.Position + Vector2.Left * 8) ||
            flipped.State != SpikedBeetleState.Wandering ||
            !flipped.FlipHitPending ||
            flipped.InvincibilityCounter != -16 ||
            flipped.KnockbackCounter != 8 ||
            _sound.PlayRequestsFor(SoundId.SndBombLand) !=
                bombLandSounds + 1,
            "ITEM_SHOVEL did not write the Spiked Beetle's pending just-hit " +
            "status with ENEMYDMG_$10 and its collision sound.");

        _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            flipped.State != SpikedBeetleState.Flipped ||
            !flipped.FlippedCollision ||
            flipped.FlipHitPending ||
            flipped.Counter1 != 180 ||
            flipped.Angle != 0x18 ||
            flipped.ZFixed != 0 ||
            flipped.SpeedZ != -384 ||
            flipped.AnimationIndex != 1 ||
            _sound.PlayRequestsFor(SoundId.SndBombLand) !=
                bombLandSounds + 2,
            "The shovel just-hit update did not enter flipped state `$0b`, " +
            "switch collision/animation, reverse its recovery angle, and jump.");
        var flippedMouthTarget = _entities.EntityAdapters<SpikedBeetleRoomEntity>().Single(actor => actor.Node == flipped);
        FailIf(flippedMouthTarget.DimitriCollisionMode != 0x51 ||
            new DimitriDatabase(AgesGameContent.AssetRoot).CanSwallow(flippedMouthTarget.DimitriCollisionMode),
            "Overturned Spiked Beetle did not switch to the non-edible mouth row $51.");

        _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            flipped.Counter1 != 180 ||
            flipped.ZFixed != -384 ||
            flipped.SpeedZ != -360 ||
            flipped.KnockbackCounter != 1 ||
            !Mathf.IsEqualApprox(
                flipped.Position.X, flipStart.X + 0.875f) ||
            !Mathf.IsEqualApprox(flipped.Position.Y, flipStart.Y),
            "The first flipped recoil update did not preserve counter `$b4`, " +
            "apply gravity `$18`, and move away at SPEED_e0.");

        int bounceUpdates = 1;
        while (flipped.KnockbackCounter != 0 && bounceUpdates++ < 120)
            _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            flipped.KnockbackCounter != 0 ||
            flipped.ZFixed != 0 ||
            flipped.State != SpikedBeetleState.Flipped ||
            flipped.Counter1 != 180 ||
            bounceUpdates >= 120,
            "The source half-speed bounce did not finish on the ground before " +
            "the 180-update flipped wait began.");

        _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            flipped.Counter1 != 179,
            "Flipped wait state `$0b` did not begin after recoil completed.");

        FailIf(
            !flipTarget.ApplyNativeShovelCollision(
                flipped.CollisionBounds.Grow(0.25f),
                flipped.Position + Vector2.Left * 8) ||
            !flipped.FlipHitPending,
            "A grounded flipped Spiked Beetle did not accept a repeat " +
            "ITEM_SHOVEL collision.");
        _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            flipped.FlippedRebound ||
            flipped.KnockbackCounter != 0x0b ||
            flipped.Counter1 != 179,
            "A grounded shield/shovel repeat hit incorrectly restarted the " +
            "flipped bounce instead of preserving ordinary knockback.");
        while (flipped.KnockbackCounter != 0)
            flipped.UpdateFrame(_player.Position);

        while (flipped.Counter1 > 60)
            flipped.UpdateFrame(_player.Position);
        float shakeStartX = flipped.Position.X;
        flipped.UpdateFrame(_player.Position);
        FailIf(
            flipped.Counter1 != 59 ||
            !Mathf.IsEqualApprox(flipped.Position.X, shakeStartX - 1.0f),
            "The last-second Spiked Beetle warning did not index `$01,$ff," +
            "$ff,$01` from the post-decrement counter.");

        while (flipped.Counter1 > 1)
            flipped.UpdateFrame(_player.Position);
        float flipBackStartX = flipped.Position.X;
        flipped.UpdateFrame(_player.Position);
        FailIf(
            flipped.State != SpikedBeetleState.FlippingBack ||
            flipped.FlippedCollision ||
            flipped.Speed != 30 ||
            flipped.ZFixed != 0 ||
            flipped.SpeedZ != -384 ||
            flipped.AnimationIndex != 0 ||
            !Mathf.IsEqualApprox(
                flipped.Position.X, flipBackStartX + 1.0f),
            "Counter zero did not restore normal collision, increment xh, " +
            "select SPEED_c0, and begin the source flip-back jump.");

        int flipBackUpdates = 0;
        while (flipped.State == SpikedBeetleState.FlippingBack &&
            flipBackUpdates++ < 120)
        {
            flipped.UpdateFrame(_player.Position);
        }
        FailIf(
            flipped.State != SpikedBeetleState.Wandering ||
            flipped.ZFixed != 0 ||
            flipped.Speed != 10 ||
            flipBackUpdates >= 120,
            "The flip-back state did not land through gravity `$18` and " +
            "return to ordinary SPEED_40 wandering.");

        LoadValidationRoom(4, 0x44);
        beetles = _entities.Entities<SpikedBeetleCharacter>();
        _player.WarpTo(new Vector2(-100, -100), recordSafe: false);
        _entities.AdvanceEntityFrames(update, _player);
        SpikedBeetleCharacter charger = beetles[0];
        charger.Position = FindChargePath(_currentRoom);
        _player.WarpTo(
            charger.Position + Vector2.Right * 32,
            recordSafe: false);
        _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            charger.State != SpikedBeetleState.Charging ||
            charger.Counter2 != 150 ||
            charger.Speed != 10 ||
            charger.Angle != 0x08,
            "The inclusive eight-pixel axis check did not begin the cardinal " +
            "150-counter SPEED_40 charge.");
        Vector2 chargeStart = charger.Position;
        charger.UpdateFrame(_player.Position);
        FailIf(
            charger.Counter2 != 149 ||
            charger.Speed != 10 ||
            !Mathf.IsEqualApprox(
                charger.Position.X, chargeStart.X + 0.25f),
            "Charge update 1 did not pre-decrement counter2 and retain " +
            $"SPEED_40 (state={charger.State}, counter={charger.Counter2}, " +
            $"speed={charger.Speed}, start={chargeStart}, " +
            $"position={charger.Position}).");
        charger.UpdateFrame(_player.Position);
        FailIf(
            charger.Counter2 != 148 ||
            charger.Speed != 15 ||
            !Mathf.IsEqualApprox(
                charger.Position.X, chargeStart.X + 0.625f),
            "Charge counter `$94` did not add SPEED_20 before movement.");
        for (int frame = 0; frame < 36; frame++)
            charger.UpdateFrame(_player.Position);
        FailIf(
            charger.Counter2 != 112 ||
            charger.Speed != 60 ||
            charger.State != SpikedBeetleState.Charging,
            "The charge did not accelerate every four updates to the " +
            "SPEED_180 cap without treating counter2 as a timeout.");

        // keep the spatial fixture open to isolate ecom_decCounter2 beyond
        // one room's traversal distance. Its 112 remaining ticks reach zero
        // without ending the charge; subsequent ticks must not wrap to $ff.
        for (int frame = 1; frame <= 114; frame++)
        {
            charger.Position = chargeStart;
            charger.UpdateFrame(_player.Position);
            FailIf(charger.Counter2 != Math.Max(0, 112 - frame) ||
                charger.Speed != 60 || charger.State != SpikedBeetleState.Charging,
                $"ENEMY_SPIKED_BEETLE $14 charge timer update {frame}: " +
                $"expected counter=${Math.Max(0, 112 - frame):x2}/SPEED_180, " +
                $"got counter=${charger.Counter2:x2}/speed=${charger.Speed:x2}.");
        }

        _random.RestoreState(randomSnapshot);
        _player.RefillHealth();
        GD.Print(
            "Validated six fixed ENEMY_SPIKED_BEETLE records including room " +
            "4:44's three instances, imported dual animations, shared RNG, " +
            "armored midpoint clink, single-owner lifetime, sword-preserving " +
            "11/19/25-frame Link recoil, source item rows, shovel just-hit " +
            "ordering, flipped collision, " +
            "half-speed airborne recoil, grounded repeat bumps, 180-update " +
            "wait/60-update shake, flip-back jump, and SPEED_40-to-180 " +
            "cardinal charge.");
    }

    [Godot.IgnoreMember]
    private void ValidateKeese()
    {
        var database = new EnemyDatabase(AgesGameContent.AssetRoot);
        List<RoomObjectRecord> keesePlacements =
            EnemyPlacements(database, EnemyId.Keese, 0x00, 0x01);
        FailIf(
            keesePlacements.Count != 53 ||
            keesePlacements.Sum(source => source.Count) != 158,
            $"Expected 53 ENEMY_KEESE room records / 158 instances, got " +
            $"{keesePlacements.Count} / " +
            $"{keesePlacements.Sum(source => source.Count)}.");

        EnemyAdjacentWallResolver adjacentWalls =
            EnemyAdjacentWallResolver.Shared;
        EnemyAdjacentWallOffsetRecord diagonalFirst =
            adjacentWalls.Offset(octant: 1, probe: 0);
        EnemyAdjacentWallOffsetRecord diagonalSecond =
            adjacentWalls.Offset(octant: 1, probe: 1);
        EnemyAdjacentWallOffsetRecord topDownFirst =
            adjacentWalls.TopDownOffset(octant: 1, probe: 0);
        EnemyAdjacentWallOffsetRecord topDownLast =
            adjacentWalls.TopDownOffset(octant: 1, probe: 3);
        FailIf(
            diagonalFirst.YDelta != -4 || diagonalFirst.XDelta != -5 ||
            diagonalSecond.YDelta != 0 || diagonalSecond.XDelta != 9 ||
            topDownFirst.YDelta != -9 || topDownFirst.XDelta != -4 ||
            topDownLast.YDelta != 10 || topDownLast.XDelta != 0 ||
            !topDownFirst.Source.Contains(
                "ecom_topDownAdjacentWallOffsetTable",
                StringComparison.Ordinal) ||
            !diagonalFirst.Source.Contains(
                "object_code/common/enemies/commonCode.s",
                StringComparison.Ordinal) ||
            adjacentWalls.BounceAngleRecord(0).Angle != 0x10 ||
            adjacentWalls.BounceAngleRecord(0x18).Angle != 0x18 ||
            EnemyAdjacentWallResolver.OctantForAngle(ObjectAngle.Up) != 0 ||
            EnemyAdjacentWallResolver.OctantForAngle(0x04) != 1 ||
            EnemyAdjacentWallResolver.OctantForAngle(ObjectAngle.Right) != 2 ||
            EnemyAdjacentWallResolver.OctantForAngle(0x1f) != 7,
            "The imported ecom adjacent-wall offsets, bounce angles, " +
            "source identity, or rounded-octant lookup changed.");

        var diagonalPoints = new List<Vector2I>();
        EnemyAdjacentWallProbe diagonalProbe = adjacentWalls.Probe(
            new Vector2(154, 3),
            0x04,
            point =>
            {
                diagonalPoints.Add(point);
                return point.X < 0 || point.X >= 160 ||
                    point.Y < 0 || point.Y >= 128;
            });
        Vector2I[] expectedDiagonalPoints =
        [
            new(149, -1),
            new(158, -1),
            new(160, 2),
            new(160, 8)
        ];
        FailIf(
            !diagonalPoints.SequenceEqual(expectedDiagonalPoints) ||
            diagonalProbe.Bitset != 0x0f ||
            !diagonalProbe.YBlocked || !diagonalProbe.XBlocked ||
            adjacentWalls.BounceAngle(0x04, diagonalProbe) != 0x14,
            "ecom_getAdjacentWallsBitset no longer applies its four " +
            "signed Y/X pairs cumulatively at a diagonal corner.");

        LoadValidationRoom(4, 0x39);
        FailIf(
            _entities.Entities<KeeseCharacter>().Count != 2 || _entities.Entities<KeeseCharacter>().Exists(keese => keese.Record.SubId != 1),
            $"Room 4:39 should contain two random-position ENEMY_KEESE subid `$01 objects, " +
            $"got {_entities.Entities<KeeseCharacter>().Count}.");

        KeeseCharacter approachKeese = _entities.Entities<KeeseCharacter>()[0];
        FailIf(!approachKeese.InitializationPending || approachKeese.Visible || approachKeese.SpriteHeight != 0,
            "Parsing Keese must leave state-zero visibility/Z/RNG work for the native object visit.");
        _entities.AdvanceEntityFrames(1.0 / 60.0,_player);
        FailIf(
            approachKeese.SpriteHeight != -1,
            "Keese subid `$01 did not preserve its original z-height `$ff.");
        approachKeese.Position = new Vector2(80, 80);
        _player.WarpTo(new Vector2(128, 80));
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            approachKeese.State != KeeseState.Moving ||
            approachKeese.Counter1 != 12 || approachKeese.Counter2 != 12 ||
            !approachKeese.Flying,
            "Keese subid `$01 did not wake inside strict Manhattan distance `$31 with 12x12 counters.");

        for (int frame = 0; frame < 4; frame++)
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            approachKeese.CurrentAnimationFrame != 1,
            "Flying Keese did not switch OAM frames after the original 4 animation calls.");
        for (int frame = 4; frame < 144; frame++)
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            approachKeese.State != KeeseState.Resting || approachKeese.Flying,
            "Keese subid `$01 did not return to rest after 12 turning intervals of 12 updates.");

        LoadValidationRoom(4, 0xcb);
        _entities.AdvanceEntityFrames(1.0 / 60.0,_player);
        FailIf(
            _entities.Entities<KeeseCharacter>().Count != 4 || _entities.Entities<KeeseCharacter>().Exists(keese => keese.Record.SubId != 0),
            $"Room 4:cb should contain four random-position ENEMY_KEESE subid `$00 objects, " +
            $"got {_entities.Entities<KeeseCharacter>().Count}.");

        KeeseCharacter normalKeese = _entities.Entities<KeeseCharacter>()[0];
        // keep the target hitbox independent of the room-wide RNG stream.
        // Earlier exact-RNG interaction loads may legitimately place another
        // random Keese near the validation's synthetic $30/$30 target.
        for (int index = 1; index < _entities.Entities<KeeseCharacter>().Count; index++)
        {
            _entities.Entities<KeeseCharacter>()[index].Position =
                new Vector2(0xc0 + index * 8, 0x20 + index * 16);
        }
        normalKeese.Position = new Vector2(48, 48);
        _player.WarpTo(new Vector2(160, 120));
        _entities.AdvanceEntityFrames(31.0 / 60.0, _player);
        FailIf(
            normalKeese.State != KeeseState.Resting || normalKeese.Counter1 != 1,
            "Normal Keese did not preserve its original 32-update initial rest counter.");
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            normalKeese.State != KeeseState.Moving || !normalKeese.Flying ||
            normalKeese.Counter1 is < 0xc0 or > 0xff,
            "Normal Keese did not choose its original random `$c0-`$ff flight counter and angle.");

        KeeseDefinition boundaryRecord =
            ResolveKeese(
                database,
                RoomEnemyPlacements(database, 4, 0xcb, EnemyId.Keese, 0x00)[0]);
        OracleRoomData boundaryRoom = _world.LoadRoom(4, 0xcb);
        (string Axis, int SkippedCalls, int InitialAngle,
            Vector2 Position, int ReflectedAngle)[] keeseBoundaryCases =
        [
            ("vertical", 20, 0x00, new Vector2(80, 3), 0x10),
            ("horizontal", 22, 0x08,
                new Vector2(boundaryRoom.Width - 6, 64), 0x18),
            ("corner", 1, 0x04,
                new Vector2(boundaryRoom.Width - 6, 3), 0x14)
        ];
        foreach ((string axis, int skippedCalls, int initialAngle,
            Vector2 position, int reflectedAngle) in keeseBoundaryCases)
        {
            var boundaryRandom = new OracleRandom();
            // state zero consumes the common var3d draw before flight RNG.
            for (int call = 0; call < skippedCalls; call++)
                boundaryRandom.Next();
            var boundaryKeese = new KeeseCharacter();
            boundaryKeese.Initialize(
                boundaryRecord,
                boundaryRoom,
                new Vector2(80, 64),
                boundaryRandom);
            boundaryKeese.InitializeStateZero();
            for (int frame = 0; frame < 0x20; frame++)
                boundaryKeese.UpdateFrame(Vector2.Zero, frame);
            FailIf(
                boundaryKeese.State != KeeseState.Moving ||
                boundaryKeese.Angle != initialAngle,
                $"The {axis} Keese boundary fixture did not select " +
                $"source angle `${initialAngle:x2}.");
            boundaryKeese.Position = position;
            boundaryKeese.UpdateFrame(Vector2.Zero, 0x20);
            FailIf(
                boundaryKeese.Angle != reflectedAngle,
                $"Keese did not reflect its {axis} boundary contact from " +
                $"`${initialAngle:x2} to `${reflectedAngle:x2}.");
            boundaryKeese.Free();
        }

        _player.RefillHealth();
        _player.WarpTo(normalKeese.Position, recordSafe: false);
        int healthBeforeContact = _player.HealthQuarters;
        int damageSoundRequests = _sound.PlayRequestsFor(SoundId.SndDamageLink);
        StepGameplayUpdates(1, Vector2.Zero);
        FailIf(
            _player.HealthQuarters != healthBeforeContact || (_player.PendingContactDamageRaw & 0xff) != 0xfc ||
            !Mathf.IsEqualApprox(_player.InvincibilityFrames, 0x22) ||
            !Mathf.IsEqualApprox(_player.KnockbackFrames, 0x0f) ||
            _sound.LastPlayRequestForValidation() !=
                SoundId.SndDamageLink ||
            _sound.PlayRequestsFor(SoundId.SndDamageLink) != damageSoundRequests + 1,
            "Keese contact did not publish raw damage $fc, 34 invincibility updates, " +
            "15 knockback updates, and SND_DAMAGE_LINK $5f.");
        StepGameplayUpdates(1, Vector2.Zero);
        FailIf(
            _player.HealthQuarters != healthBeforeContact - 2 || _player.PendingContactDamageRaw != 0 ||
            _sound.PlayRequestsFor(SoundId.SndDamageLink) != damageSoundRequests + 1,
            "Keese contact bypassed Link's invincibility counter or replayed SND_DAMAGE_LINK $5f.");

        _player.WarpTo(normalKeese.Position + Vector2.Down * 16.0f);
        // keese.s -> enemyDie -> objectCopyPosition copies YH/XH/ZH
        // into the cleared PART slot, discarding fractional coordinates.
        Vector2 expectedPuffPosition = normalKeese.Position.Floor() +
            Vector2.Right * 2.0f * 0x08 +
            Vector2.Down * normalKeese.SpriteHeight;
        int countBeforeSword = _entities.Entities<KeeseCharacter>().Count;
        int killSoundsBeforeSword =
            _sound.PlayRequestsFor(SoundId.SndKillEnemy);
        _entities.ApplySwordHit(normalKeese.CollisionBounds.Grow(1.0f),
            normalKeese.Position + Vector2.Left * 16.0f);
        _entities.ResolvePostObjectCollisions(_player);
        FailIf(
            !normalKeese.NativeHitPending || !normalKeese.PendingKnockbackDeath ||
            normalKeese.CollisionEnabled ||
            _entities.Entities<KeeseCharacter>().Count != countBeforeSword ||
            _sound.PlayRequestsFor(SoundId.SndKillEnemy) !=
                killSoundsBeforeSword,
            "The lethal level-1 sword hit did not retain ENEMY_KEESE for " +
            "its collision-disabled recoil.");
        normalKeese.UpdateFrame(_player.Position, 0); // JUST_HIT consumes the next visit before recoil.
        for (int frame = 1; frame <= 0x08; frame++)
            normalKeese.UpdateFrame(_player.Position, frame);
        FailIf(
            _entities.Entities<KeeseCharacter>().Count != countBeforeSword ||
            normalKeese.KnockbackCounter != 0 ||
            _sound.PlayRequestsFor(SoundId.SndKillEnemy) !=
                killSoundsBeforeSword,
            "Lethal ENEMY_KEESE recoil did not complete before the death update.");
        normalKeese.UpdateFrame(_player.Position, 0x09);
        _entities.AdvanceEntityFrames(0.0, _player);
        FailIf(
            _entities.Entities<KeeseCharacter>().Count != countBeforeSword - 1 ||
            _sound.PlayRequestsFor(SoundId.SndKillEnemy) !=
                killSoundsBeforeSword + 1,
            "ENEMY_KEESE did not die with one SND_KILLENEMY request on " +
            "the update after recoil.");
        FailIf(
            _entities.Entities<EnemyDeathPuffEffect>().Count != 1 ||
            _entities.Entities<EnemyDeathPuffEffect>()[0].Position != expectedPuffPosition ||
            _entities.Entities<EnemyDeathPuffEffect>()[0].HighKnockback ||
            _entities.Entities<EnemyDeathPuffEffect>()[0].EnemyId != 0x32 ||
            _entities.Entities<EnemyDeathPuffEffect>()[0].DurationFrames != 20 ||
            _entities.Entities<EnemyDeathPuffEffect>()[0].CurrentPalette != 2,
            "Defeating Keese did not create the ordinary 20-update PART_ENEMY_DESTROYED puff at its visual position.");

        KeeseCharacter transitionKeese = _entities.Entities<KeeseCharacter>()[0];
        int transitionCounter = transitionKeese.Counter1;
        OracleRoomData incomingRoom = _world.LoadRoom(4, 0x39);
        _entities.BeginScreenTransition(4, incomingRoom, Vector2.Left * incomingRoom.Width);
        _entities.AdvanceEntityFrames(1.0, _player);
        FailIf(
            _entities.OutgoingEntities<KeeseCharacter>().Count != 3 || _entities.Entities<KeeseCharacter>().Count != 2 ||
            _entities.OutgoingEntities<EnemyDeathPuffEffect>().Count != 1 ||
            _entities.OutgoingEntities<EnemyDeathPuffEffect>()[0].ElapsedFrames != 1 ||
            transitionKeese.Counter1 != transitionCounter ||
            !_entities.Entities<KeeseCharacter>()[0].TransitionDrawOffset.IsEqualApprox(Vector2.Left * incomingRoom.Width),
            $"Scrolling must retain/freeze outgoing Keese, admit the pending puff once, then freeze it and preload destination Keese. Puff elapsed={_entities.OutgoingEntities<EnemyDeathPuffEffect>().FirstOrDefault()?.ElapsedFrames}, outgoing={_entities.OutgoingEntities<KeeseCharacter>().Count}, incoming={_entities.Entities<KeeseCharacter>().Count}.");
        _entities.SetScreenTransitionOffsets(
            Vector2.Right * 4.0f,
            Vector2.Left * (incomingRoom.Width - 4.0f));
        FailIf(
            !_entities.OutgoingEntities<EnemyDeathPuffEffect>()[0].TransitionDrawOffset.IsEqualApprox(Vector2.Right * 4.0f),
            "The death puff did not move with its outgoing room during scrolling.");
        _entities.FinishScreenTransition();
        FailIf(
            _entities.OutgoingEntities<KeeseCharacter>().Count != 0 || _entities.OutgoingEntities<EnemyDeathPuffEffect>().Count != 0 ||
            !_entities.Entities<KeeseCharacter>()[0].TransitionDrawOffset.IsEqualApprox(Vector2.Zero),
            "Keese/death-puff transition ownership and offsets were not normalized after scrolling.");

        KeeseCharacter burningKeese = _entities.Entities<KeeseCharacter>()[0];
        burningKeese.Position = new Vector2(64, 64);
        _player.WarpTo(new Vector2(152, 112), recordSafe: false);
        int keeseBeforeBurn = _entities.Entities<KeeseCharacter>().Count;
        int killSoundsBeforeBurn =
            _sound.PlayRequestsFor(SoundId.SndKillEnemy);
        SeedRecord emberRecord =
            SeedSatchelDatabase.For(AgesGameContent.AssetRoot).Ember;
        EmberSeedEffect attachedFlame = _entities.Spawn<EmberSeedEffect>(
            new EmberSeedSpawn(
                burningKeese.Position - emberRecord.RightOffset,
                Vector2I.Right, emberRecord, 4));
        void BurnStep()
        {
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
            _entities.ResolvePostObjectCollisions(_player);
        }
        // collisionEffect27 allocates a separate PART$12 and publishes
        // ENEMYDMG_2c; the contacted ITEM$20 retains its own lifetime.
        for (int visit = 0; visit < 8 && !attachedFlame.HasPendingNativeCollision; visit++)
            BurnStep();
        FailIf(!attachedFlame.HasPendingNativeCollision || attachedFlame.CollisionEnabled ||
            burningKeese.Health != 0 || !burningKeese.NativeHitPending || burningKeese.StunCounter != 90 ||
            burningKeese.NativeCollisionEnabled || burningKeese.IsDead ||
            _entities.Entities<KeeseCharacter>().Count != keeseBeforeBurn ||
            _entities.Entities<BurningEnemyPart>().Count != 1,
            "COLLISIONEFFECT_BURN did not publish the separate PART and original enemy status.");
        BurnStep();
        var burningPart = _entities.Entities<BurningEnemyPart>().Single();
        FailIf(burningPart.Counter != 58 || burningKeese.Health != 1 ||
            burningKeese.NativeHitPending || burningPart.Position != burningKeese.Position.Floor(),
            "PART_BURNING_ENEMY must borrow health on its first native part update.");
        KeeseState burningState = burningKeese.State;
        int burningCounter1 = burningKeese.Counter1;
        int burningCounter2 = burningKeese.Counter2;

        burningKeese.Position += new Vector2(3, 2);
        BurnStep();
        FailIf(burningPart.Position != burningKeese.Position.Floor() || burningPart.Counter != 57,
            "PART_BURNING_ENEMY did not follow its related enemy on the next visit.");
        for (int update = 0; update < 56; update++) BurnStep();
        FailIf(burningPart.Counter != 1 || burningKeese.State != burningState ||
            burningKeese.Counter1 != burningCounter1 || burningKeese.Counter2 != burningCounter2 ||
            _entities.Entities<KeeseCharacter>().Count != keeseBeforeBurn,
            "PART_BURNING_ENEMY did not stun Keese through its final nonzero counter.");
        BurnStep();
        FailIf(_entities.Entities<BurningEnemyPart>().Count != 0 || burningKeese.Health != 0 || burningKeese.IsDead,
            "The flame must restore zero health before the following enemy visit.");
        BurnStep();
        FailIf(_entities.Entities<EmberSeedEffect>().Count != 0 ||
            _entities.Entities<KeeseCharacter>().Count != keeseBeforeBurn - 1 ||
            _entities.Entities<EnemyDeathPuffEffect>().Count != 1 ||
            _sound.PlayRequestsFor(SoundId.SndKillEnemy) != killSoundsBeforeBurn + 1,
            "The following enemy visit must retire the burned Keese and create its puff.");

        // reproduce the edge case where the moving seed narrowly misses but
        // its already-landed flame overlaps the enemy on a later collision pass.
        KeeseCharacter edgeKeese = _entities.Entities<KeeseCharacter>().Single();
        edgeKeese.Position = new Vector2(180, 120);
        foreach (SwordEnemyCharacter swordEnemy in
            _entities.Entities<SwordEnemyCharacter>())
        {
            swordEnemy.Position = new Vector2(16, 16);
        }
        _player.WarpTo(new Vector2(220, 150), recordSafe: false);
        EmberSeedEffect landedFlame = _entities.Spawn<EmberSeedEffect>(
            new EmberSeedSpawn(
                new Vector2(80, 80), Vector2I.Up, emberRecord, 4));
        for (int update = 0; update < 9; update++)
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            landedFlame.State != EmberState.Burning ||
            landedFlame.FlameCounter != 0x3a ||
            !landedFlame.CollisionEnabled,
            "The edge-hit regression could not establish an active landed Ember flame.");

        float edgeOverlap = emberRecord.CollisionRadiusX +
            edgeKeese.Record.CollisionRadiusX - 1.0f;
        edgeKeese.Position = landedFlame.Position + Vector2.Right * edgeOverlap;
        int edgeKillSounds =
            _sound.PlayRequestsFor(SoundId.SndKillEnemy);
        BurnStep();
        KeeseState edgeState = edgeKeese.State;
        int edgeCounter1 = edgeKeese.Counter1;
        int edgeCounter2 = edgeKeese.Counter2;
        FailIf(!landedFlame.HasPendingNativeCollision || landedFlame.CollisionEnabled ||
            edgeKeese.Health != 0 || !edgeKeese.NativeHitPending ||
            _entities.Entities<BurningEnemyPart>().Count != 1,
            "A landed Ember ITEM touching the Keese edge must allocate its own PART$12.");
        BurnStep();
        var edgePart = _entities.Entities<BurningEnemyPart>().Single();
        FailIf(edgePart.Counter != 58 || edgePart.Position != edgeKeese.Position.Floor() || edgeKeese.Health != 1,
            "The edge-contact flame did not adopt its related native enemy.");
        for (int update = 0; update < 57; update++) BurnStep();
        FailIf(edgePart.Counter != 1 || edgeKeese.State != edgeState ||
            edgeKeese.Counter1 != edgeCounter1 || edgeKeese.Counter2 != edgeCounter2,
            "The edge-contact Ember part did not retain its enemy through burn counter 1.");
        BurnStep();
        FailIf(_entities.Entities<BurningEnemyPart>().Count != 0 || edgeKeese.Health != 0 || edgeKeese.IsDead,
            "The edge-contact flame must restore health before the next enemy visit.");
        BurnStep();
        FailIf(_entities.Entities<EmberSeedEffect>().Count != 0 ||
            _entities.Entities<KeeseCharacter>().Count != 0 ||
            _entities.Entities<EnemyDeathPuffEffect>().Count != 1 ||
            _sound.PlayRequestsFor(SoundId.SndKillEnemy) != edgeKillSounds + 1,
            "An edge-contact Ember burn must retire its enemy on the next visit.");

        var normalPuff = new EnemyDeathPuffEffect();
        normalPuff.Initialize(AgesGameContent.AssetRoot, Vector2.Zero);
        for (int frame = 1; frame <= 20; frame++)
        {
            normalPuff.UpdateFrame(frame);
            FailIf(
                frame == 1 &&
                (normalPuff.AnimationFrame != 0 || normalPuff.CurrentPalette != 2),
                "PART_ENEMY_DESTROYED changed frame/palette before its first 2-update record elapsed.");
            FailIf(
                frame == 2 &&
                (normalPuff.AnimationFrame != 1 || normalPuff.CurrentPalette != 3),
                "PART_ENEMY_DESTROYED did not advance after 2 updates and toggle OAM flags `$0a -> `$0b.");
            FailIf(
                frame < 20 && normalPuff.Finished,
                "The ordinary enemy death puff ended before 20 updates.");
        }
        FailIf(
            !normalPuff.Finished || normalPuff.ElapsedFrames != 20,
            "The ordinary enemy death puff did not end after 20 updates.");
        normalPuff.Free();

        var highKnockbackPuff = new EnemyDeathPuffEffect();
        highKnockbackPuff.Initialize(AgesGameContent.AssetRoot, Vector2.Zero, highKnockback: true);
        for (int frame = 1; frame <= 28; frame++)
        {
            highKnockbackPuff.UpdateFrame(frame);
            FailIf(
                frame == 6 && highKnockbackPuff.AnimationFrame != 3,
                "The high-knockback death puff did not enter its extra 8-update burst frame.");
            FailIf(
                frame < 28 && highKnockbackPuff.Finished,
                "The high-knockback enemy death puff ended before 28 updates.");
        }
        FailIf(
            !highKnockbackPuff.Finished || highKnockbackPuff.DurationFrames != 28,
            "The high-knockback enemy death puff did not end after 28 updates.");
        highKnockbackPuff.Free();
        _player.RefillHealth();

        GD.Print("Validated 53 imported ENEMY_KEESE room records, subid `$00/`$01 timing, " +
            "original RNG-driven flight, 4-update wing animation, collision radii, contact damage, " +
            "invincibility/knockback counters, flying and landed-edge 59-update Ember burn/stun, " +
            "one-hit level-1 sword defeat, common 20/28-update " +
            "death puffs with SND_KILLENEMY and palette toggling, and retained/preloaded scrolling.");
    }

    [Godot.IgnoreMember]
    private void ValidateOctoroks()
    {
        var database = new EnemyDatabase(AgesGameContent.AssetRoot);
        List<RoomObjectRecord> octorokPlacements =
            EnemyPlacements(database, EnemyId.Octorok, 0x00, 0x01, 0x02);
        FailIf(
            octorokPlacements.Count != 33 ||
            octorokPlacements.Sum(source => source.Count) != 48,
            $"Expected 33 ENEMY_OCTOROK room records / 48 instances, got " +
            $"{octorokPlacements.Count} / " +
            $"{octorokPlacements.Sum(source => source.Count)}.");
        OctorokProjectileRecord projectile = database.OctorokProjectile;
        FailIf(
            projectile.TileBase != 0x0c || projectile.Palette != 3 ||
            projectile.CollisionRadiusY != 2 || projectile.CollisionRadiusX != 2 ||
            projectile.DamageQuarters != 2 || projectile.SpeedRaw != 0x50,
            "PART_OCTOROK_PROJECTILE did not retain tile `$0c, palette 3, radius 2x2, " +
            "half-heart damage, and SPEED_200 (`$50).");

        LoadValidationRoom(0, 0x74);
        List<OctorokCharacter> octoroks =
            _entities.Entities<OctorokCharacter>();
        OctorokCharacter red =
            octoroks.Find(octorok => octorok.Record.SubId == 0)!;
        OctorokCharacter fastRed =
            octoroks.Find(octorok => octorok.Record.SubId == 1)!;
        FailIf(
            octoroks.Count != 2 || red is null || fastRed is null ||
            red.Record.SpeedRaw != 0x14 || fastRed.Record.SpeedRaw != 0x1e ||
            red.Record.Health != 2 || red.Record.DamageQuarters != 1,
            "Room 0:74 did not load one random red and one fast-red Octorok with " +
            "SPEED_80/SPEED_c0, two health, and quarter-heart contact damage.");

        int redCount = _entities.Entities<OctorokCharacter>().Count;
        // room construction retains state0; admit its first dispatch before
        // this direct collision fixture applies a sword to the visible pose.
        red.UpdateFrame(_player.Position);
        FailIf(
            !_entities.ApplySwordHit(red.CollisionBounds.Grow(1.0f), red.Position + Vector2.Down * 16.0f) ||
            !red.PendingKnockbackDeath ||
            _entities.Entities<OctorokCharacter>().Count != redCount ||
            _entities.Entities<EnemyDeathPuffEffect>().Count != 0,
            "A lethal level-1 sword hit did not retain the two-health red " +
            "Octorok for recoil.");
        while (red.KnockbackCounter > 0)
            red.UpdateFrame(_player.Position);
        red.UpdateFrame(_player.Position);
        _entities.AdvanceEntityFrames(0.0, _player);
        FailIf(
            _entities.Entities<OctorokCharacter>().Count != redCount - 1 ||
            _entities.Entities<EnemyDeathPuffEffect>().Count != 1 ||
            _entities.Entities<EnemyDeathPuffEffect>()[0].EnemyId != 0x09,
            "The red Octorok did not create its ordinary ENEMY_OCTOROK " +
            "`$09 death puff after lethal recoil.");

        LoadValidationRoom(1, 0xbc);
        FailIf(
            _entities.Entities<OctorokCharacter>().Count != 2 ||
            _entities.Entities<OctorokCharacter>().Exists(octorok => octorok.Record.SubId != 2) ||
            !_entities.Entities<OctorokCharacter>().Exists(octorok => octorok.Position == new Vector2(0x48, 0x48)) ||
            !_entities.Entities<OctorokCharacter>().Exists(octorok => octorok.Position == new Vector2(0x58, 0x48)),
            "Room 1:bc did not preserve its fixed blue Octoroks at `$48,`$48 and `$58,`$48.");

        OctorokCharacter blue = _entities.Entities<OctorokCharacter>()[0];
        OctorokCharacter otherBlue = _entities.Entities<OctorokCharacter>()[1];
        FailIf(
            blue.Record.Health != 3 || blue.Record.DamageQuarters != 2 ||
            blue.Record.CounterMask != 3,
            "Blue Octorok subid `$02 did not retain three health, half-heart contact damage, " +
            "and decision mask `$03.");

        _player.WarpTo(new Vector2(144, 120), recordSafe: false);
        // State zero loads live health/graphics before we stage a later
        // firing pose, just as the original object dispatcher would.
        blue.UpdateFrame(_player.Position);
        otherBlue.UpdateFrame(_player.Position);
        otherBlue.SetStateForValidation(OctorokState.Standing, counter1: 1000);
        blue.SetStateForValidation(
            OctorokState.Shooting, counter1: 0x10, angle: ObjectAngle.Left);
        for (int frame = 1; frame < 0x10; frame++)
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            _entities.Entities<OctorokRockProjectile>().Count != 0 || blue.Counter1 != 1,
            "ENEMY_OCTOROK fired before completing its original `$10-update windup.");
        Vector2 projectileOrigin = blue.Position;
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            _entities.Entities<OctorokRockProjectile>().Count != 1 ||
            _entities.Entities<OctorokRockProjectile>()[0].State !=
                HostileProjectileState.Flying ||
            _entities.Entities<OctorokRockProjectile>()[0].ElapsedFrames != 1 ||
            _entities.Entities<OctorokRockProjectile>()[0].Position != projectileOrigin ||
            blue.State != OctorokState.Standing || blue.Counter1 != 0x20,
            "ENEMY_OCTOROK did not spawn PART_OCTOROK_PROJECTILE after 16 updates and " +
            "enter its 32-update post-shot stand.");

        OctorokRockProjectile rock = _entities.Entities<OctorokRockProjectile>()[0];
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            rock.Position != projectileOrigin + Vector2.Left * 2.0f,
            "The Octorok rock did not move at SPEED_200 (2 pixels/update).");
        for (int frame = 0; frame < 4; frame++)
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        _entities.ApplySwordHit(rock.CollisionBounds.Grow(1.0f), _player.Position);
        FailIf(rock.NativeHitPending || rock.State != HostileProjectileState.Flying,
            "Sword contact must be queued until the post-object collision pass.");
        _entities.ResolvePostObjectCollisions(_player);
        FailIf(!rock.NativeHitPending || rock.State != HostileProjectileState.Flying,
            "The level-1 sword must publish the rock hit without advancing its PART state.");
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            rock.NativeHitPending || rock.State != HostileProjectileState.Bouncing ||
            rock.Angle != 0x08 || rock.Counter != 0x20,
            "The next PART visit must reverse the Octorok rock and start its `$20-update bounce.");
        for (int frame = 1; frame < 0x20; frame++)
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            rock.Finished || _entities.Entities<OctorokRockProjectile>().Count != 1 || rock.Counter != 1,
            "The deflected Octorok rock ended before bounce update `$20.");
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            _entities.Entities<OctorokRockProjectile>().Count != 0,
            "The deflected Octorok rock survived bounce update `$20.");

        blue = _entities.Entities<OctorokCharacter>()[0];
        otherBlue.SetStateForValidation(OctorokState.Standing, counter1: 1000);
        int blueCount = _entities.Entities<OctorokCharacter>().Count;
        FailIf(
            !_entities.ApplySwordHit(
                blue.CollisionBounds.Grow(1.0f), blue.Position + Vector2.Left * 16.0f) ||
            blue.Health != 1 || blue.InvincibilityCounter != 0x10 ||
            blue.KnockbackCounter != 0x08 || _entities.Entities<OctorokCharacter>().Count != blueCount,
            "A blue Octorok did not survive its first level-1 sword hit with one health, " +
            "16 invincibility updates, and 8 SPEED_200 knockback updates. Got " +
            $"health {blue.Health}, invincibility {blue.InvincibilityCounter}, " +
            $"knockback {blue.KnockbackCounter}, count {_entities.Entities<OctorokCharacter>().Count}/{blueCount}.");
        FailIf(
            _entities.ApplySwordHit(blue.CollisionBounds.Grow(1.0f), _player.Position),
            "Blue Octorok invincibility accepted a second immediate sword hit.");
        for (int frame = 0; frame < 0x10; frame++)
            blue.UpdateFrame(_player.Position);
        FailIf(
            blue.InvincibilityCounter != 0 || blue.KnockbackCounter != 0 ||
            !_entities.ApplySwordHit(
                blue.CollisionBounds.Grow(1.0f),
                blue.Position + Vector2.Left * 16.0f) ||
            !blue.PendingKnockbackDeath ||
            _entities.Entities<OctorokCharacter>().Count != blueCount ||
            _entities.Entities<EnemyDeathPuffEffect>().Count != 0,
            "A blue Octorok did not become vulnerable after 16 updates " +
            "and begin lethal recoil on the second sword hit.");
        while (blue.KnockbackCounter > 0)
            blue.UpdateFrame(_player.Position);
        blue.UpdateFrame(_player.Position);
        _entities.AdvanceEntityFrames(0.0, _player);
        FailIf(
            _entities.Entities<OctorokCharacter>().Count != blueCount - 1 ||
            _entities.Entities<EnemyDeathPuffEffect>().Count != 1 ||
            _entities.Entities<EnemyDeathPuffEffect>()[0].EnemyId != 0x09,
            "The blue Octorok did not die after its lethal recoil.");

        OctorokCharacter transitionOctorok = _entities.Entities<OctorokCharacter>()[0];
        transitionOctorok.SetStateForValidation(
            OctorokState.Standing, counter1: 1000, angle: ObjectAngle.Up);
        OctorokRockProjectile transitionRock = _entities.Spawn<OctorokRockProjectile>(
            new OctorokRockSpawn(transitionOctorok.Position, Angle: ObjectAngle.Up));
        OracleRoomData incomingRoom = _world.LoadRoom(0, 0x74);
        _entities.BeginScreenTransition(0, incomingRoom, Vector2.Left * incomingRoom.Width);
        int frozenCounter = transitionOctorok.Counter1;
        int frozenRockFrames = transitionRock.ElapsedFrames;
        _entities.AdvanceEntityFrames(1.0, _player);
        FailIf(
            _entities.OutgoingEntities<OctorokCharacter>().Count != 1 || _entities.OutgoingEntities<OctorokRockProjectile>().Count != 1 ||
            _entities.Entities<OctorokCharacter>().Count != 2 || transitionOctorok.Counter1 != frozenCounter ||
            transitionRock.ElapsedFrames != frozenRockFrames + 1 || transitionRock.State == HostileProjectileState.Initializing ||
            !_entities.Entities<OctorokCharacter>()[0].TransitionDrawOffset.IsEqualApprox(Vector2.Left * incomingRoom.Width),
            $"Scrolling must retain/freeze outgoing Octoroks, admit the pending rock once, then freeze it and preload destination Octoroks. Rock elapsed={transitionRock.ElapsedFrames}/{frozenRockFrames}, outgoing={_entities.OutgoingEntities<OctorokCharacter>().Count}, incoming={_entities.Entities<OctorokCharacter>().Count}.");
        _entities.FinishScreenTransition();
        FailIf(
            _entities.OutgoingEntities<OctorokCharacter>().Count != 0 || _entities.OutgoingEntities<OctorokRockProjectile>().Count != 0 ||
            !_entities.Entities<OctorokCharacter>()[0].TransitionDrawOffset.IsEqualApprox(Vector2.Zero),
            "Octorok/rock transition ownership and offsets were not normalized after scrolling.");

        var drops = new ItemDropDatabase(AgesGameContent.AssetRoot);
        int octorokProbabilityRolls = 0;
        for (int roll = 0; roll < 64; roll++)
        {
            if (drops.ProbabilityAllows(4, roll))
                octorokProbabilityRolls++;
        }
        FailIf(
            drops.EnemyTableRecord(EnemyId.Octorok) != 0x8e || octorokProbabilityRolls != 24 ||
            drops.ChooseDrop(EnemyId.Octorok, 0, 0) != ItemDropDatabase.Heart,
            "ENEMY_OCTOROK `$09 did not preserve drop record `$8e, its 24-of-64 " +
            "probability `$04, and supported heart/rupee set `$0e.");

        _player.RefillHealth();
        GD.Print("Validated 33 imported ENEMY_OCTOROK room records / 48 instances, random and fixed " +
            "red/fast-red/blue subids, movement/combat attributes, 16-update firing, SPEED_200 rocks, " +
            "sword deflection, 32-update bounce, two-hit blue combat, scrolling, and `$8e item drops.");
    }

    [Godot.IgnoreMember]
    private void ValidateScentSeedAttraction()
    {
        const double update = 1.0 / 60.0;
        ScentSeedAttractionBehaviorProfile profile =
            EnemyBehaviorTables.For(AgesGameContent.AssetRoot).ScentSeedAttraction;
        FailIf(
            profile.State != 4 || profile.AngleRefreshMask != 0x0f ||
            profile.CardinalRounding != 4 || profile.CardinalMask != 0x18 ||
            profile.Sources.Count != 4,
            "The imported ecom_checkScentSeedActive / " +
            "ecom_updateAngleToScentSeed constants diverged from source.");

        SeedRecord scent = SeedSatchelDatabase.For(AgesGameContent.AssetRoot).Scent;
        LoadValidationRoom(1, 0xbc);
        List<OctorokCharacter> blues =
            _entities.Entities<OctorokCharacter>();
        foreach (var actor in blues) actor.UpdateFrame(_player.Position);
        OctorokCharacter struck = blues[0];
        blues[1].Position = new Vector2(0x18, 0x68);
        struck.SetStateForValidation(
            OctorokState.Standing, counter1: 1000, angle: ObjectAngle.Left);
        _player.WarpTo(new Vector2(-100, -100), recordSafe: false);
        _sound.ClearPlayRequestAudit();
        EmberSeedEffect collided = _entities.Spawn<EmberSeedEffect>(
            new EmberSeedSpawn(
                struck.Position - scent.UpOffset,
                Vector2I.Up,
                scent,
                _activeGroup));
        _entities.AdvanceEntityFrames(update, _player);
        _entities.ResolvePostObjectCollisions(_player);
        // Native item collisions run after the item's own visit. The
        // seed consumes the published hit on its following visit.
        FailIf(!collided.HasPendingNativeCollision || struck.Health != 1,
            "The original late Scent collision must publish the hit before the next item visit.");
        _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            collided.State != EmberState.Dissipating ||
            collided.ScentTarget is not null || struck.Health != 1 ||
            _sound.PlayRequestsFor(SoundId.SndPirateBell) != 1 ||
            _sound.PlayRequestsFor(SoundId.SndDamageEnemy) != 1,
            "ITEM_SCENT_SEED's standard `$9c collision did not apply damage " +
            "`$fe and enter the short, non-attracting collision effect.");

        LoadValidationRoom(1, 0xbc);
        blues = _entities.Entities<OctorokCharacter>();
        foreach (var actor in blues) actor.UpdateFrame(_player.Position);
        OctorokCharacter follower = blues[0];
        // This fixture deliberately stages var3d=$00 to exercise its
        // wrapping $ff->$f0 aim-refresh boundary independent of RNG.
        SomariaPrivate<ScentSeedAttraction>(follower, "_scentAttractionCache").Initialize(0);
        follower.Position = new Vector2(0x28, 0x38);
        blues[1].Position = new Vector2(0x18, 0x68);
        follower.SetStateForValidation(
            OctorokState.Standing, counter1: 1000, angle: ObjectAngle.Up);
        blues[1].SetStateForValidation(
            OctorokState.Standing, counter1: 1000, angle: ObjectAngle.Left);
        Vector2 scentPoint = (
            from y in Enumerable.Range(5, 2)
            from x in Enumerable.Range(6, 3)
            let point = new Vector2(x * 16 + 8, y * 16 + 8)
            where _currentRoom.GetTerrainInfo(point).Hazard == HazardType.None
            select point).First();
        EmberSeedEffect lure = _entities.Spawn<EmberSeedEffect>(
            new EmberSeedSpawn(
                scentPoint + new Vector2(0, 10),
                Vector2I.Up,
                scent,
                _activeGroup));
        for (int frame = 0; frame < 9; frame++)
            _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            lure.State != EmberState.Scent || lure.ScentTarget is not null ||
            follower.State == OctorokState.FollowingScentSeed,
            "The landed Scent Seed attracted an Octorok on its landing update.");
        _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            lure.ScentTarget != scentPoint ||
            follower.State != OctorokState.FollowingScentSeed ||
            follower.ScentAttractionCounter != 0xff || follower.Angle != 0,
            "The item-before-enemy pass did not publish the Scent Seed target " +
            "and enter Octorok state `$04 on the following update.");
        for (int frame = 0; frame < 14; frame++)
            _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            follower.ScentAttractionCounter != 0xf1 || follower.Angle != 0,
            "ecom_updateAngleToScentSeed refreshed before its wrapping " +
            "16-update var3d boundary.");
        _entities.AdvanceEntityFrames(update, _player);
        FailIf(
            follower.ScentAttractionCounter != 0xf0 ||
            follower.Angle is not (ObjectAngle.Right or ObjectAngle.Down),
            "The Octorok did not acquire and cardinalize the target on scent " +
            "attraction update 16.");
        int remainingUpdates = 0;
        while (!lure.Finished && remainingUpdates < 0x140)
        {
            _entities.AdvanceEntityFrames(update, _player);
            remainingUpdates++;
        }
        FailIf(
            !lure.Finished || remainingUpdates is < 0x100 or > 0x130 ||
            follower.State != OctorokState.Deciding,
            "The Scent Seed zero-counter item pass did not make its Octorok " +
            "leave state `$04 in the same update.");

        LoadValidationRoom(0, 0x84);
        _player.WarpTo(new Vector2(-100, -100), recordSafe: false);
        _entities.AdvanceEntityFrames(update, _player);
        ArrowMoblinCharacter arrow =
            _entities.Entities<ArrowMoblinCharacter>().Single();
        int initialArrowScentCounter = arrow.ScentAttractionCounter;
        arrow.UpdateFrame(_player.Position, arrow.Position + new Vector2(48, 32));
        int arrowRandomCalls = _entities.RandomCalls;
        arrow.UpdateFrame(_player.Position);
        FailIf(
            arrow.State != ArrowMoblinState.Moving ||
            arrow.ScentAttractionCounter != ((initialArrowScentCounter - 1) & 0xff) ||
            _entities.RandomCalls != arrowRandomCalls + 1,
            "ENEMY_ARROW_MOBLIN did not cardinally follow scent or retain " +
            "its angle while consuming only the exit duration RNG.");

        LoadValidationRoom(4, 0x2c);
        _entities.AdvanceEntityFrames(update, _player);
        ArrowMoblinCharacter shrouded =
            _entities.Entities<ArrowMoblinCharacter>()[0];
        int initialShroudedScentCounter = shrouded.ScentAttractionCounter;
        shrouded.UpdateFrame(
            _player.Position, shrouded.Position + new Vector2(48, 32));
        FailIf(
            shrouded.Record.Id != 0x22 ||
            shrouded.State != ArrowMoblinState.FollowingScentSeed ||
            shrouded.ScentAttractionCounter != ((initialShroudedScentCounter - 1) & 0xff),
            "The shared ENEMY_SHROUDED_STALFOS arrow handler did not enter " +
            "its source scent state `$04.");

        LoadValidationRoom(4, 0x17);
        _entities.AdvanceEntityFrames(update, _player);
        BoomerangMoblinCharacter boomerang =
            _entities.Entities<BoomerangMoblinCharacter>()[0];
        boomerang.UpdateFrame(
            _player.Position, boomerang.Position + new Vector2(48, 32));
        int boomerangRandomCalls = _entities.RandomCalls;
        boomerang.UpdateFrame(_player.Position);
        FailIf(
            boomerang.State !=
                BoomerangMoblinCharacterMoblinState.Moving ||
            boomerang.ScentAttractionCounter != 0xff ||
            _entities.RandomCalls != boomerangRandomCalls + 2,
            "ENEMY_BOOMERANG_MOBLIN did not follow scent and restore its " +
            "duration-then-angle two-RNG route on exit.");

        LoadValidationRoom(4, 0x1c);
        _entities.AdvanceEntityFrames(update, _player);
        RopeCharacter rope = _entities.Entities<RopeCharacter>()[0];
        int ropeScentCounter = rope.ScentAttractionCounter;
        rope.UpdateFrame(
            _player.Position, rope.Position + new Vector2(48, 32));
        FailIf(
            rope.State != RopeState.FollowingScentSeed ||
            rope.SpeedRaw != 0x32 || rope.ScentAttractionCounter != ((ropeScentCounter - 1) & 0xff),
            "ENEMY_ROPE did not follow scent at source SPEED_140.");
        rope.UpdateFrame(_player.Position);
        FailIf(
            rope.State != RopeState.Wandering || rope.SpeedRaw != 0x0f,
            "ENEMY_ROPE did not restore SPEED_60 and state `$09 after scent ended.");

        LoadValidationRoom(0, 0xb9);
        _entities.AdvanceEntityFrames(update, _player);
        SandCrabCharacter crab =
            _entities.Entities<SandCrabCharacter>()[0];
        int initialCrabScentCounter = crab.ScentAttractionCounter;
        crab.UpdateFrame(crab.Position + new Vector2(48, 32));
        FailIf(
            crab.State != SandCrabState.FollowingScentSeed ||
            crab.ScentAttractionCounter != ((initialCrabScentCounter - 1) & 0xff) ||
            crab.SpeedRaw is not (ObjectSpeed.Speed40 or ObjectSpeed.Speed100),
            "ENEMY_SAND_CRAB did not use its axis-specific scent speed.");
        crab.UpdateFrame();
        FailIf(crab.State != SandCrabState.ChoosingDirection,
            "ENEMY_SAND_CRAB did not return to state `$08 after scent ended.");

        LoadValidationRoom(4, 0x30);
        // seed the sword's var3d independently of the preceding crab pair. Aim refreshes on its first step.
        _random.RestoreState(_random.CaptureState() with { Rng1 = 1, Rng2 = 0 });
        _entities.AdvanceEntityFrames(update, _player);
        SwordEnemyCharacter sword =
            _entities.Entities<SwordEnemyCharacter>()[0];
        // aim inward so a placement on the east edge cannot wrap the target's X byte.
        Vector2 diagonalTarget = sword.Position + new Vector2(
            sword.Position.X < _currentRoom.Width / 2 ? 64 : -64,
            sword.Position.Y < _currentRoom.Height / 2 ? 32 : -32);
        int initialSwordScentCounter = sword.ScentAttractionCounter;
        for (int frame = 0; frame < 16; frame++)
            sword.UpdateFrame(_player.Position, diagonalTarget);
        FailIf(
            sword.State != SwordEnemyState.FollowingScentSeed ||
            sword.ScentAttractionCounter != ((initialSwordScentCounter - 16) & 0xff) ||
            (sword.Angle & 0x07) == 0,
            $"Expected a diagonal scent angle after 16 updates, got {sword.State}, angle {sword.Angle}, " +
            $"var3d {initialSwordScentCounter} to {sword.ScentAttractionCounter} at {sword.Position}.");
        sword.UpdateFrame(_player.Position);
        FailIf(
            sword.State != SwordEnemyState.Wandering ||
            (sword.Angle & 0x07) != 0 || sword.Counter2 == 0,
            "The sword-enemy handler did not cardinalize and restore its " +
            "state-$08 cooldown after scent ended.");

        GD.Print("Validated ITEM_SCENT_SEED item-before-enemy publication, " +
            "standard `$9c/`$fe hit, 16-update angle refresh, cardinal/non-cardinal " +
            "movement, exact zero-counter exit, and source-compatible Octorok, " +
            "Arrow Moblin/Shrouded Stalfos, Boomerang Moblin, Rope, Sand Crab, " +
            "and sword-enemy state transitions.");
    }

    [Godot.IgnoreMember]
    private void ValidateArrowMoblins()
    {
        static Vector2 OnScreenTarget(Vector2 origin, int angle) =>
            angle switch
            {
                ObjectAngle.Up => new Vector2(origin.X, 0),
                ObjectAngle.Right => new Vector2(
                    OracleRoomData.ViewportWidth - 1, origin.Y),
                ObjectAngle.Down => new Vector2(
                    origin.X, OracleRoomData.ViewportHeight - 1),
                ObjectAngle.Left => new Vector2(0, origin.Y),
                _ => throw new InvalidOperationException(
                    $"Invalid cardinal Arrow Moblin angle ${angle:x2}.")
            };

        var database = new EnemyDatabase(AgesGameContent.AssetRoot);
        ImportedEnemyDefinition definition = database.ImportedEnemy(EnemyId.ArrowMoblin);
        IReadOnlyList<RoomObjectRecord> roomRecords =
            database.GetRoomObjects(0, 0x84);
        FailIf(
            definition is not
            {
                Id: EnemyId.ArrowMoblin,
                SubId: 0x00,
                Sprites: ["spr_moblin"],
                TileBase: 0,
                Palette: 2,
                RadiusY: 6,
                RadiusX: 6,
                DamageQuarters: 2,
                Health: 3,
                Animations.Length: 4
            } ||
            roomRecords.Count != 1 ||
            roomRecords[0] is not
            {
                Order: 0,
                Kind: RoomObjectKind.RandomEnemy,
                Id: 0x0c,
                SubId: 0x00,
                Flags: 0x20,
                Count: 1
            },
            "Room 0:84 did not retain its one imported random-position " +
            "ENEMY_ARROW_MOBLIN $0c:$00 record and red-Moblin definition.");

        OracleRoomData room = _world.LoadRoom(0, 0x84);
        var random = new OracleRandom();
        var predictor = new OracleRandom();
        predictor.BeginRoomParse();
        predictor.Next(); // bank0.s:enemyStandardUpdate initializes var3d.
        int expectedInitialAngle = predictor.Next().Value & 0x18;
        int expectedInitialCounter =
            0x30 + (predictor.Next().Value & 0x3f);

        var validationRoot = new Node
        {
            Name = "ArrowMoblinValidation"
        };
        AddChild(validationRoot);
        using var fixture = RoomEntityValidationFixture.ForRoot(
            validationRoot, new() { Enemies = database, Random = random });
        RoomEntityManager manager = fixture.Manager;
        manager.LoadRoom(0, room);

        List<ArrowMoblinCharacter> moblins =
            manager.Entities<ArrowMoblinCharacter>();
        FailIf(
            moblins.Count != 1 || manager.RoomEnemyCount != 1 ||
            moblins[0].State != ArrowMoblinState.Uninitialized ||
            manager.RandomCalls != 256,
            "Room 0:84 did not instantiate exactly one counted " +
            "ENEMY_ARROW_MOBLIN after the original 256-call placement shuffle.");

        Vector2 originalPlayerPosition = _player.Position;
        _player.WarpTo(new Vector2(-0x100, -0x100), recordSafe: false);
        manager.AdvanceEntityFrames(1.0 / 60.0, _player);
        ArrowMoblinCharacter moblin = moblins[0];
        FailIf(
            moblin.State != ArrowMoblinState.Moving ||
            moblin.Angle != expectedInitialAngle ||
            moblin.Counter != expectedInitialCounter ||
            manager.RandomCalls != 259,
            "ENEMY_ARROW_MOBLIN state 0 did not consume var3d, direction then duration " +
            "RNG and enter its imported cardinal SPEED_80 route.");

        for (int update = 0;
             update < 0x80 && moblin.State == ArrowMoblinState.Moving;
             update++)
        {
            manager.AdvanceEntityFrames(1.0 / 60.0, _player);
        }
        FailIf(
            moblin.State != ArrowMoblinState.Turning ||
            moblin.Counter != 0x08 ||
            manager.Entities<EnemyArrowProjectile>().Count != 0,
            "ENEMY_ARROW_MOBLIN did not enter its eight-update stand without " +
            "firing at the end of the initial route.");

        int expectedFirstShotAngle = predictor.Next().Value & 0x18;
        int expectedFirstShotCounter =
            0x30 + (predictor.Next().Value & 0x3f);
        for (int update = 0; update < 7; update++)
            manager.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            moblin.State != ArrowMoblinState.Turning ||
            moblin.Counter != 1 ||
            manager.Entities<EnemyArrowProjectile>().Count != 0 ||
            manager.RandomCalls != 259,
            "ENEMY_ARROW_MOBLIN consumed RNG or fired before the eighth standing update.");

        Vector2 firstShotOrigin = moblin.Position;
        _player.WarpTo(
            OnScreenTarget(firstShotOrigin, expectedFirstShotAngle),
            recordSafe: false);
        manager.AdvanceEntityFrames(1.0 / 60.0, _player);
        Vector2 expectedArrowOffset = expectedFirstShotAngle switch
        {
            0x00 => new Vector2(-5, -8),
            0x08 => new Vector2(8, 2),
            0x10 => new Vector2(5, 8),
            0x18 => new Vector2(-8, 2),
            _ => throw new InvalidOperationException(
                $"Invalid cardinal Arrow Moblin angle ${expectedFirstShotAngle:x2}.")
        };
        List<EnemyArrowProjectile> arrows =
            manager.Entities<EnemyArrowProjectile>();
        FailIf(
            moblin.State != ArrowMoblinState.Moving ||
            moblin.Angle != expectedFirstShotAngle ||
            moblin.Counter != expectedFirstShotCounter ||
            moblin.MoveCycles != 1 ||
            manager.RandomCalls != 261 ||
            arrows.Count != 1 ||
            arrows[0].State != HostileProjectileState.Flying ||
            arrows[0].ElapsedFrames != 1 ||
            // ecom_spawnProjectile copies high XY into a cleared PART.
            arrows[0].Position != firstShotOrigin.Floor() + expectedArrowOffset,
            "ENEMY_ARROW_MOBLIN did not fire PART_ENEMY_ARROW on its first " +
            "eligible facing route, or the child moved during its state-0 update.");

        _player.WarpTo(new Vector2(-0x100, -0x100), recordSafe: false);
        for (int update = 0;
             update < 0x80 && moblin.State == ArrowMoblinState.Moving;
             update++)
        {
            manager.AdvanceEntityFrames(1.0 / 60.0, _player);
        }
        FailIf(
            moblin.State != ArrowMoblinState.Turning ||
            moblin.Counter != 0x08,
            "ENEMY_ARROW_MOBLIN did not finish its second route.");

        int expectedSecondAngle = predictor.Next().Value & 0x18;
        int expectedSecondCounter =
            0x30 + (predictor.Next().Value & 0x3f);
        for (int update = 0; update < 7; update++)
            manager.AdvanceEntityFrames(1.0 / 60.0, _player);
        HashSet<EnemyArrowProjectile> arrowsBeforeEvenCycle =
            manager.Entities<EnemyArrowProjectile>().ToHashSet();
        _player.WarpTo(
            OnScreenTarget(moblin.Position, expectedSecondAngle),
            recordSafe: false);
        manager.AdvanceEntityFrames(1.0 / 60.0, _player);
        List<EnemyArrowProjectile> arrowsAfterEvenCycle =
            manager.Entities<EnemyArrowProjectile>();
        FailIf(
            moblin.State != ArrowMoblinState.Moving ||
            moblin.Angle != expectedSecondAngle ||
            moblin.Counter != expectedSecondCounter ||
            moblin.MoveCycles != 2 ||
            manager.RandomCalls != 263 ||
            arrowsAfterEvenCycle.Any(arrow =>
                !arrowsBeforeEvenCycle.Contains(arrow)),
            "ENEMY_ARROW_MOBLIN did not suppress PART_ENEMY_ARROW on its " +
            "second, even-numbered route change.");

        _player.WarpTo(originalPlayerPosition, recordSafe: false);
        manager.Clear();
        manager.Dispose();
        RemoveChild(validationRoot);
        validationRoot.Free();

        GD.Print("Validated room 0:84's imported ENEMY_ARROW_MOBLIN $0c:$00, " +
            "256-call placement parse, direction/duration RNG order, SPEED_80 route, " +
            "eight-update stand, alternate facing-only shots, and same-update " +
            "PART_ENEMY_ARROW state-0 offset without premature movement.");
    }

    [Godot.IgnoreMember]
    private void ValidateHostileProjectileLifecycle()
    {
        var database = new EnemyDatabase(AgesGameContent.AssetRoot);
        OracleRoomData room = _world.LoadRoom(1, 0xbc);
        Vector2 originalPlayerPosition = _player.Position;
        _player.WarpTo(new Vector2(-0x100, -0x100), recordSafe: false);

        Vector2 rockOrigin = Vector2.Zero;
        bool foundTerrainEdge = false;
        for (int y = 8; y < room.Height - 8 && !foundTerrainEdge; y++)
        for (int x = 8; x < room.Width - 2; x++)
        {
            Vector2 candidate = new(x, y);
            if (!room.IsSolid(candidate) &&
                room.IsSolid(candidate + Vector2.Right * 2.0f))
            {
                rockOrigin = candidate;
                foundTerrainEdge = true;
                break;
            }
        }
        FailIf(
            !foundTerrainEdge,
            "Room 1:bc has no edge for the hostile-projectile " +
            "source-order regression.");

        Vector2 collisionPosition =
            rockOrigin + Vector2.Right * 2.0f;
        var rock = new OctorokRockProjectile();
        rock.Initialize(
            room,
            _runtimeState,
            rockOrigin,
            angle: ObjectAngle.Right);
        var arrow = new EnemyArrowProjectile();
        var arrowMemory = OracleRuntimeState.CreateInitialized(OracleGame.Ages);
        arrow.Initialize(
            EnemyArrowDatabase.For(AgesGameContent.AssetRoot).Record,
            room,
            arrowMemory,
            collisionPosition - new Vector2(8, 2), // native right-facing state-zero offset.
            angle: ObjectAngle.Right);
        for (int offset = 0; offset < 4; offset++) arrowMemory.SetWramByte(0xcec0 + offset, 0xa5);

        rock.UpdateFrame(_player);
        arrow.UpdateFrame(_player);
        rock.UpdateFrame(_player);
        arrow.UpdateFrame(_player);
        FailIf(rock.State != HostileProjectileState.Flying || rock.Position != collisionPosition,
            "PART_OCTOROK_PROJECTILE must enter the solid tile before its next current-position probe.");
        FailIf(_runtimeState.ReadWramByte(0xcec2) != 0 || _runtimeState.ReadWramByte(0xcec3) != 2,
            "PART $18's first rightward movement must publish X=$0200 to its own WRAM.");
        rock.UpdateFrame(_player);
        FailIf(
            rock.State != HostileProjectileState.CollisionPending ||
            rock.Position != collisionPosition + Vector2.Right * 2 ||
            arrow.State != HostileProjectileState.Bouncing ||
            arrow.Position != collisionPosition ||
            arrow.Counter != 0x20 ||
            arrow.Angle != 0x18,
            "PART_OCTOROK_PROJECTILE and PART_ENEMY_ARROW lost their " +
            "distinct current-tile-pending versus current-tile-immediate " +
            "collision order.");
        FailIf(Enumerable.Range(0, 4).Any(offset => arrowMemory.ReadWramByte(0xcec0 + offset) != 0xa5),
            "Arrow initialization and current-tile bounce setup must return before movement scratch writes.");
        FailIf(
            rock.DeflectWithSword(),
            "PART_OCTOROK_PROJECTILE accepted a sword collision after " +
            "entering its collision-pending state.");

        rock.UpdateFrame(_player);
        FailIf(
            rock.State != HostileProjectileState.Bouncing ||
            rock.Counter != 0x20 ||
            rock.Angle != 0x18 ||
            rock.CollisionBounds.Size != new Vector2(4, 4) ||
            arrow.CollisionBounds.Size != new Vector2(12, 6) ||
            arrow.DeflectWithSword() || arrow.Counter != 0x20,
            "The shared bounce must retain native radii while disabling later collisions.");

        rock.UpdateFrame(_player);
        arrow.UpdateFrame(_player);
        Vector2 firstBouncePosition =
            collisionPosition + Vector2.Left * 0.25f;
        FailIf(arrowMemory.ReadWramByte(AgesWramAddress.wTmpcec0) != 0 || arrowMemory.ReadWramByte(0xcec1) != 0 ||
            arrowMemory.ReadWramByte(0xcec2) != 0xc0 || arrowMemory.ReadWramByte(0xcec3) != 0xff,
            "Arrow bounce must publish SPEED_40 angle$18 as Y=$0000/X=$ffc0.");
        FailIf(
            rock.Position != firstBouncePosition + Vector2.Right * 2 ||
            arrow.Position != firstBouncePosition ||
            rock.Counter != 0x1f ||
            arrow.Counter != 0x1f ||
            rock.ZFixed != -0xe0 ||
            arrow.ZFixed != -0xe0,
            "The shared partCommon bounce did not independently retain " +
            "SPEED_40, speedZ -$00e0, gravity $0e, and the first counter " +
            "decrement.");

        for (int update = 0; update < 30; update++)
        {
            rock.UpdateFrame(_player);
            arrow.UpdateFrame(_player);
        }
        FailIf(
            rock.Finished || arrow.Finished ||
            rock.Counter != 1 || arrow.Counter != 1,
            "The shared hostile-projectile bounce ended before update $20.");
        for (int offset = 0; offset < 4; offset++) arrowMemory.SetWramByte(0xcec0 + offset, 0xa5);
        rock.UpdateFrame(_player);
        arrow.UpdateFrame(_player);
        FailIf(Enumerable.Range(0, 4).Any(offset => arrowMemory.ReadWramByte(0xcec0 + offset) != 0xa5),
            "Arrow counter-zero deletion must return before writing movement scratch.");
        FailIf(
            !rock.Finished || !arrow.Finished,
            "The shared hostile-projectile bounce survived counter zero.");

        rock.Free();
        arrow.Free();
        _player.WarpTo(originalPlayerPosition, recordSafe: false);
        GD.Print(
            "Validated the data-driven hostile-projectile lifecycle: common " +
            "Link/shield/lifetime plumbing and exact 32-update SPEED_40 bounce, " +
            "plus PART_OCTOROK_PROJECTILE destination/pending and " +
            "PART_ENEMY_ARROW current-tile/immediate collision order.");
    }

    [Godot.IgnoreMember]
    private void ValidateEnemySwordKnockback()
    {
        static bool CanOccupy(OracleRoomData room, Vector2 center)
        {
            Vector2[] samples =
            [
                center + new Vector2(-5, -4),
                center + new Vector2(5, -4),
                center + new Vector2(-5, 6),
                center + new Vector2(5, 6)
            ];
            return samples.All(sample =>
                sample.X >= 0 && sample.X < room.Width &&
                sample.Y >= 0 && sample.Y < room.Height &&
                !room.IsSolid(sample));
        }

        LoadValidationRoom(1, 0xbc);
        OctorokCharacter blocked =
            _entities.Entities<OctorokCharacter>()[0];
        _entities.Entities<OctorokCharacter>()[1].Position =
            new Vector2(-100, -100);
        Vector2 blockedOrigin = Vector2.Zero;
        bool foundBlockedOrigin = false;
        for (int y = 4; y < _currentRoom.Height - 6 &&
            !foundBlockedOrigin; y++)
        {
            for (int x = 5; x < _currentRoom.Width - 7; x++)
            {
                var origin = new Vector2(x, y);
                if (CanOccupy(_currentRoom, origin) &&
                    (_currentRoom.IsSolid(
                        origin + new Vector2(6, -1)) ||
                     _currentRoom.IsSolid(
                        origin + new Vector2(6, 5))))
                {
                    blockedOrigin = origin;
                    foundBlockedOrigin = true;
                    break;
                }
            }
        }
        FailIf(!foundBlockedOrigin, "Room 1:bc has no usable enemy knockback collision edge.");

        (EnemyKnockbackStrength Strength, int Invincibility, int Counter)[]
            profiles =
            [
                (EnemyKnockbackStrength.Low, 0x10, 0x08),
                (EnemyKnockbackStrength.Normal, 0x15, 0x0b),
                (EnemyKnockbackStrength.High, 0x1a, 0x0f)
            ];
        _sound.ClearPlayRequestAudit();
        int acceptedOctorokHits = 0;
        foreach ((EnemyKnockbackStrength strength, int invincibility, int counter)
            in profiles)
        {
            blocked.Position = blockedOrigin;
            blocked.Health = 0x40;
            blocked.InvincibilityCounter = 0;
            blocked.SetStateForValidation(
                OctorokState.Standing,
                counter1: 1000);
            FailIf(
                !_entities.ApplySwordHit(
                    blocked.CollisionBounds.Grow(1),
                    blockedOrigin + Vector2.Left * 16.0f,
                    damage: 1,
                    knockbackStrength: strength) ||
                blocked.Health != 0x3f ||
                blocked.InvincibilityCounter != invincibility ||
                blocked.KnockbackCounter != counter ||
                blocked.KnockbackAngle != 0x08,
                $"{strength} sword response did not produce " +
                $"{invincibility}/{counter} invincibility/knockback " +
                "counters and an away-from-source angle.");
            acceptedOctorokHits++;
            FailIf(
                _sound.PlayRequestsFor(
                    SoundId.SndDamageEnemy) != acceptedOctorokHits,
                $"ENEMY_OCTOROK's accepted {strength} sword hit did not " +
                "request exactly one SND_DAMAGE_ENEMY through the common " +
                "collision effect.");

            blocked.UpdateFrame(_player.Position);
            FailIf(
                blocked.Position != blockedOrigin ||
                blocked.KnockbackCounter != 0 ||
                blocked.InvincibilityCounter != invincibility - 1 ||
                blocked.Counter1 != 1000,
                $"{strength} sword knockback did not stop immediately " +
                "at solid terrain while pausing the enemy handler.");
        }

        LoadValidationRoom(4, 0x1e);
        GhiniCharacter ghini =
            _entities.Entities<GhiniCharacter>().Single();
        ghini.UpdateFrame(); // declare source state8 before exercising collision/recoil.
        (string Axis, Vector2 Position, Vector2 Source, int Angle)[]
            knockbackBoundaryCases =
            [
                ("vertical", new Vector2(80, 3),
                    new Vector2(80, 19), 0x00),
                ("horizontal", new Vector2(_currentRoom.Width - 6, 64),
                    new Vector2(_currentRoom.Width - 22, 64), 0x08),
                ("corner", new Vector2(_currentRoom.Width - 6, 3),
                    new Vector2(_currentRoom.Width - 22, 19), 0x05)
            ];
        foreach ((string axis, Vector2 position, Vector2 source, int angle)
            in knockbackBoundaryCases)
        {
            ghini.Position = position;
            ghini.InvincibilityCounter = 0;
            ghini.ApplySwordKnockback(
                source,
                EnemyKnockbackStrength.Low);
            FailIf(
                ghini.KnockbackAngle != angle,
                $"The {axis} knockback fixture did not select source " +
                $"angle `${angle:x2}.");
            ghini.UpdateFrame();
            FailIf(
                ghini.Position != position || ghini.KnockbackCounter != 0,
                $"Shared knockback did not stop its {axis} movement at " +
                "the screen boundary.");
        }

        Vector2 ghiniOrigin = new(80, 80);
        Vector2 ghiniSource = new(64, 96);
        ghini.Position = ghiniOrigin;
        ghini.Health = 0x40;
        ghini.InvincibilityCounter = 0;
        _entities.ApplySwordHit(ghini.CollisionBounds.Grow(1), ghiniSource, 1, EnemyKnockbackStrength.Low);
        _entities.ResolvePostObjectCollisions(_player);
        FailIf(
            !ghini.NativeHitPending || ghini.Health != 0x3f ||
            ghini.KnockbackAngle != 0x05 ||
            ghini.KnockbackCounter != 0x08,
            "The Ghini did not begin low sword knockback on the " +
            "source-to-enemy angle.");
        ghini.UpdateFrame(); // JUST_HIT consumes a visit before common recoil.
        FailIf(ghini.KnockbackCounter != 8 || ghini.Position != ghiniOrigin,
            "Ghini JUST_HIT must retain the complete native recoil interval.");
        for (int frame = 1; frame < 0x08; frame++)
            ghini.UpdateFrame();
        FailIf(
            ghini.KnockbackCounter != 1 ||
            ghini.State != GhiniState.Choosing,
            "Low sword knockback did not retain its final counter update " +
            "or fully pause the Ghini handler.");
        ghini.UpdateFrame();
        Vector2 expectedGhiniPosition = ghiniOrigin +
            new Vector2(0x1a9, -0x11c) / 256.0f * 0x08;
        FailIf(
            ghini.KnockbackCounter != 0 ||
            !ghini.Position.IsEqualApprox(expectedGhiniPosition) ||
            ghini.State != GhiniState.Choosing,
            "Low sword knockback did not move for exactly eight " +
            "SPEED_200 updates.");
        ghini.UpdateFrame();
        FailIf(
            ghini.State != GhiniState.Moving,
            "The Ghini handler did not resume on the update after " +
            "knockback counter zero.");

        ghini.Position = ghiniOrigin;
        ghini.Health = 1;
        ghini.InvincibilityCounter = 0;
        int ghiniCount = _entities.Entities<GhiniCharacter>().Count;
        int puffCount = _entities.Entities<EnemyDeathPuffEffect>().Count;
        _entities.ApplySwordHit(ghini.CollisionBounds.Grow(1), ghiniOrigin + Vector2.Left * 16.0f,
            1, EnemyKnockbackStrength.Normal);
        _entities.ResolvePostObjectCollisions(_player);
        FailIf(
            !ghini.NativeHitPending || ghini.Health != 0 ||
            !ghini.PendingKnockbackDeath ||
            ghini.CollisionEnabled ||
            !ghini.Visible ||
            ghini.KnockbackCounter != 0x0b ||
            _entities.Entities<GhiniCharacter>().Count != ghiniCount ||
            _entities.Entities<EnemyDeathPuffEffect>().Count != puffCount,
            "A lethal sword hit did not disable Ghini collision while " +
            "retaining its visible object for normal knockback.");
        ghini.UpdateFrame(); // native JUST_HIT precedes the eleven recoil visits.
        FailIf(ghini.KnockbackCounter != 0x0b || ghini.Position != ghiniOrigin,
            "Lethal Ghini JUST_HIT must preserve recoil until the next enemy visit.");
        for (int frame = 0; frame < 0x0b; frame++)
            ghini.UpdateFrame();
        Vector2 lethalKnockbackPosition =
            ghiniOrigin + Vector2.Right * 2.0f * 0x0b;
        FailIf(
            !ghini.PendingKnockbackDeath ||
            ghini.KnockbackCounter != 0 ||
            !ghini.Position.IsEqualApprox(lethalKnockbackPosition) ||
            _entities.Entities<GhiniCharacter>().Count != ghiniCount ||
            _entities.Entities<EnemyDeathPuffEffect>().Count != puffCount,
            "A lethal sword hit did not complete all 11 normal " +
            "knockback updates before death.");
        ghini.UpdateFrame();
        _entities.AdvanceEntityFrames(0.0, _player);
        FailIf(
            _entities.Entities<GhiniCharacter>().Count != ghiniCount - 1 ||
            _entities.Entities<EnemyDeathPuffEffect>().Count != puffCount + 1 ||
            !_entities.Entities<EnemyDeathPuffEffect>()[^1].Position
                .IsEqualApprox(lethalKnockbackPosition),
            "The lethal Ghini death handler did not run on the update " +
            "after knockback and create its puff at the final position.");

        LoadValidationRoom(4, 0xcc);
        ZolCharacter zol = _entities.Entities<ZolCharacter>()
            .First(enemy => enemy.Record.SubId == 0);
        zol.SetStateForValidation(
            ZolState.GreenWaiting,
            counter1: 1000,
            animation: 1);
        zol.Health = 3;
        Vector2 zolOrigin = zol.Position;
        _sound.ClearPlayRequestAudit();
        _entities.ApplySwordHit(
            zol.CollisionBounds.Grow(1),
            zol.Position + Vector2.Left * 16.0f,
            damage: 1,
            knockbackStrength: EnemyKnockbackStrength.High);
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        _entities.ResolvePostObjectCollisions(_player);
        FailIf(
            zol.Health != 2 ||
            zol.InvincibilityCounter != 0x20 ||
            zol.KnockbackCounter != 0 ||
            _sound.PlayRequestsFor(
                SoundId.SndDamageEnemy) != 1,
            "ENEMYCOLLISION_ZOL did not apply its sword-no-knockback " +
            "$20 invincibility response with one SND_DAMAGE_ENEMY request.");
        _entities.ApplySwordHit(
            zol.CollisionBounds.Grow(1),
            zol.Position,
            damage: 1,
            knockbackStrength: EnemyKnockbackStrength.Low);
        _entities.ResolvePostObjectCollisions(_player);
        FailIf(zol.Health != 2 ||
            _sound.PlayRequestsFor(
                SoundId.SndDamageEnemy) != 1,
            "The Zol no-knockback invincibility window accepted an " +
            "immediate second sword hit or replayed its damage sound.");
        zol.UpdateFrame(_player.Position);
        FailIf(
            zol.Position != zolOrigin ||
            zol.InvincibilityCounter != 0x1f ||
            zol.KnockbackCounter != 0 ||
            zol.Counter1 != 999,
            "A sword-hit Zol must consume JUST_HIT without movement or another state-counter update.");

        GD.Print("Validated collisionEffects.s low/normal/high sword responses " +
            "($10/$15/$1a invincibility, $08/$0b/$0f knockback), " +
            "away-from-source angles, exact SPEED_200 duration, blocked-terrain " +
            "cancellation, one SND_DAMAGE_ENEMY per accepted ordinary hit, " +
            "handler pause/resume, lethal-hit ordering, and Zol no-knockback " +
            "effect $0b.");
    }

    [Godot.IgnoreMember]
    private void ValidateEnemyShieldBumps()
    {
        var database = new EnemyDatabase(AgesGameContent.AssetRoot);
        var expectedEffects = new Dictionary<int, (int L1, int L2, int L3)>
        {
            [0x0f] = (0x05, 0x05, 0x05),
            [0x10] = (0x10, 0x0f, 0x0f),
            [0x11] = (0x10, 0x0f, 0x0f),
            [0x12] = (0x11, 0x10, 0x10),
            [0x13] = (0x06, 0x06, 0x06),
            [0x14] = (0x10, 0x0f, 0x0f),
            [0x17] = (0x00, 0x00, 0x05),
            [0x18] = (0x10, 0x0f, 0x0f),
            [0x1a] = (0x00, 0x00, 0x0f),
            [0x1b] = (0x10, 0x0f, 0x0f),
            [0x1c] = (0x00, 0x00, 0x05),
            [0x1d] = (0x10, 0x0f, 0x0f),
            [0x34] = (0x07, 0x06, 0x06),
            [0x16] = (0x06, 0x06, 0x06),
            [0x2b] = (0x00, 0x0f, 0x0f),
            [0x2d] = (0x10, 0x0f, 0x0f),
            [0x30] = (0x10, 0x0f, 0x0f),
            [0x1f] = (0x10, 0x0f, 0x0f),
            [0x6a] = (0x06, 0x05, 0x05),
            [0x20] = (0x10, 0x0f, 0x0f),
            [0x21] = (0x0f, 0x0f, 0x0f),
            [0x23] = (0x05, 0x05, 0x05),
            [0x25] = (0x00, 0x00, 0x00),
            [0x26] = (0x07, 0x06, 0x06),
            [0x19] = (0x00, 0x00, 0x00),
            [0x28] = (0x07, 0x06, 0x06),
            [0x22] = (0x00, 0x00, 0x00),
            [0x37] = (0x06, 0x05, 0x05),
            [0x29] = (0x10, 0x0f, 0x0f),
            [0x31] = (0x10, 0x0f, 0x0f),
            [0x33] = (0x00, 0x00, 0x00),
            [0x36] = (0x10, 0x0f, 0x0f),
            [0x38] = (0x10, 0x10, 0x10),
            [0x39] = (0x10, 0x0f, 0x0f),
            [0x3a] = (0x10, 0x0f, 0x0f),
            [0x3c] = (0x07, 0x06, 0x06),
            [0x3e] = (0x00, 0x00, 0x00),
            [0x50] = (0x00, 0x00, 0x00),
            [0x58] = (0x06, 0x05, 0x05),
            [0x5a] = (0x00, 0x00, 0x00),
            [0x6e] = (0x00, 0x00, 0x00)
        };
        var auditedCombatKeys = new HashSet<(int Id, int SubId)>();
        var auditedNonCombatKeys = new HashSet<(int Id, int SubId)>();
        for (int group = 0; group < 6; group++)
        for (int room = 0; room < 0x100; room++)
        foreach (RoomObjectRecord source in database.GetRoomObjects(group, room))
        {
            if (source.Kind is not (RoomObjectKind.RandomEnemy or
                RoomObjectKind.FixedEnemy))
            {
                continue;
            }

            EnemyHandlerDescriptor handler =
                database.EnemyHandlers.ResolveHandler(source);
            if (handler.Classification !=
                EnemyHandlerClassification.OrderedImplemented)
            {
                continue;
            }
            if (!handler.SupportsCombatSource)
            {
                auditedNonCombatKeys.Add((handler.Id, handler.SubId));
                continue;
            }

            EnemyCombatSourceDescriptor combat =
                handler.CombatSource(source, killableEnemyIndex: 1);
            int mode = combat.CollisionMode & 0x7f;
            FailIf(
                !expectedEffects.TryGetValue(mode, out var effects) ||
                ObjectCollisionDatabase.For(combat.AssetRoot).Effect(mode,1) != effects.L1 ||
                ObjectCollisionDatabase.For(combat.AssetRoot).Effect(mode,2) != effects.L2 ||
                ObjectCollisionDatabase.For(combat.AssetRoot).Effect(mode,3) != effects.L3 ||
                combat.ShieldBumpResponse(1) != BumpResponse(effects.L1) ||
                combat.ShieldBumpResponse(2) != BumpResponse(effects.L2) ||
                combat.ShieldBumpResponse(3) != BumpResponse(effects.L3) ||
                combat.AssetRoot != AgesGameContent.AssetRoot,
                $"{source.Source} did not retain the clean-US shield " +
                $"collision columns for mode ${mode:x2}.");
            auditedCombatKeys.Add((handler.Id, handler.SubId));
        }

        FailIf(
            auditedCombatKeys.Count != 104 ||
            auditedNonCombatKeys.Count != 18,
            "The shield audit did not cover all 104 implemented combat " +
            "enemy keys and 18 deliberately non-combat placed keys, including ENEMY $16, $50:$00/$01 and $63:$05-$0b.");

        RoomObjectRecord octorokSource = RoomEnemyPlacements(
            database, 0, 0x74, EnemyId.Octorok, 0x00)[0];
        OracleRoomData octorokRoom = _world.LoadRoom(0, 0x74);
        var shieldSave = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        var shieldInventory = new InventoryState(_treasures, shieldSave);
        shieldInventory.GiveTreasure(
            _treasures.GetObject("TREASURE_OBJECT_SHIELD_00"));
        shieldInventory.EquipA(TreasureId.Shield);
        var shieldWorld = new ValidationRingPlayerWorld();
        var shieldPlayer = new Player { Name = "EnemyShieldBumpPlayer" };
        AddChild(shieldPlayer);
        shieldPlayer.Initialize(
            shieldWorld,
            shieldInventory,
            new Vector2(80, 80),
            new OracleRandom());
        shieldPlayer.Face(Vector2I.Right);
        shieldPlayer.UpdateShieldForValidation(
            attackHeld: true,
            itemHeld: false);

        var octorok = new OctorokCharacter();
        octorok.Initialize(
            ResolveOctorok(database, octorokSource),
            octorokRoom,
            shieldPlayer.ShieldCollisionBounds.GetCenter(),
            new OracleRandom());
        octorok.UpdateFrame(shieldPlayer.Position); // admit state0 before direct shield contact.
        var sounds = new List<int>();
        var adapter = new OctorokRoomEntity(
            octorok,
            database.EnemyHandlers.ResolveHandler(octorokSource)
                .CombatSource(octorokSource, killableEnemyIndex: 1),
            sounds.Add, _entities);
        int linkHealth = shieldPlayer.HealthQuarters;
        adapter.HandleLinkContact(shieldPlayer);
        adapter.HandleLinkContact(shieldPlayer);
        FailIf(
            octorok.InvincibilityCounter != -0x15 ||
            octorok.KnockbackCounter != 0x0b ||
            octorok.KnockbackAngle != 0x08 ||
            shieldPlayer.HealthQuarters != linkHealth ||
            shieldPlayer.InvincibilityFrames != -0x0f ||
            shieldPlayer.KnockbackFrames != 0x13 ||
            sounds is not [SoundId.SndBombLand],
            "A raised Wooden Shield did not route an ordinary Octorok " +
            "through COLLISIONEFFECT_$10's LINKDMG/ENEMYDMG_$14 response " +
            "exactly once.");

        Vector2 linkRecoilStart = shieldPlayer.PrecisePosition;
        Input.ActionPress("attack");
        try
        {
            shieldPlayer.AdvanceApplicationUpdate();
        }
        finally
        {
            Input.ActionRelease("attack");
        }
        FailIf(
            shieldPlayer.InvincibilityFrames != -0x0e ||
            shieldPlayer.KnockbackFrames != 0x12 ||
            !shieldPlayer.IsUsingShield ||
            !Mathf.IsEqualApprox(
                shieldPlayer.PrecisePosition.X,
                linkRecoilStart.X - 1.25f) ||
            !Mathf.IsEqualApprox(
                shieldPlayer.PrecisePosition.Y,
                linkRecoilStart.Y),
            "Link did not begin the Wooden Shield's source-angle, " +
            "non-damaging 19-update recoil while retaining its held parent.");

        shieldPlayer.AdvanceApplicationUpdate();
        FailIf(
            shieldPlayer.IsUsingShield ||
            shieldPlayer.InvincibilityFrames != -0x0d ||
            shieldPlayer.KnockbackFrames != 0x11,
            "Releasing ITEM_SHIELD during recoil did not lower it while " +
            "continuing Link's collision counters.");

        shieldPlayer.UpdateShieldForValidation(
            attackHeld: false,
            itemHeld: false);
        shieldInventory.GiveTreasure(
            _treasures.GetObject("TREASURE_OBJECT_SHIELD_01"));
        for (int update = 0; update < 0x15; update++)
            octorok.UpdateFrame(shieldPlayer.Position);
        FailIf(
            octorok.InvincibilityCounter != 0 ||
            octorok.KnockbackCounter != 0,
            "The Wooden Shield bump did not expire on its source $15/$0b " +
            "counter boundaries.");
        shieldPlayer.WarpTo(
            new Vector2(80, 80),
            recordSafe: false);
        shieldPlayer.Face(Vector2I.Right);
        shieldPlayer.UpdateShieldForValidation(
            attackHeld: true,
            itemHeld: false);
        octorok.Position = shieldPlayer.ShieldCollisionBounds.GetCenter();
        adapter.HandleLinkContact(shieldPlayer);
        FailIf(
            octorok.InvincibilityCounter != -0x10 ||
            octorok.KnockbackCounter != 0x08 ||
            shieldPlayer.HealthQuarters != linkHealth ||
            shieldPlayer.InvincibilityFrames != -0x08 ||
            shieldPlayer.KnockbackFrames != 0x0b ||
            sounds is not
                [SoundId.SndBombLand,
                 SoundId.SndBombLand],
            "A raised Iron Shield did not route an ordinary Octorok through " +
            "COLLISIONEFFECT_$0f's LINKDMG/ENEMYDMG_$10 response.");

        static bool BlocksEnemyMovement(
            OracleRoomData room,
            Vector2I point)
        {
            return point.X < 0 || point.X >= room.Width ||
                point.Y < 0 || point.Y >= room.Height ||
                room.IsSolidForEnemyMovement(point, holesAreWalls: true);
        }

        // at this room 0:74 edge the side-view knockback probes allow the
        // first rightward SPEED_200 update, then stop at x=$7b.80. Both
        // source walking probe variants can move left from that legal rest.
        var wallBumpStart = new Vector2(121.5f, 22);
        Vector2 wallStop = wallBumpStart + Vector2.Right * 2.0f;
        EnemyAdjacentWallResolver wallResolver =
            EnemyAdjacentWallResolver.Shared;
        EnemyAdjacentWallProbe startProbe = wallResolver.Probe(
            wallBumpStart,
            ObjectAngle.Right,
            point => BlocksEnemyMovement(octorokRoom, point));
        EnemyAdjacentWallProbe stopProbe = wallResolver.Probe(
            wallStop,
            ObjectAngle.Right,
            point => BlocksEnemyMovement(octorokRoom, point));
        EnemyAdjacentWallProbe sideviewEscapeProbe = wallResolver.Probe(
            wallStop,
            ObjectAngle.Left,
            point => BlocksEnemyMovement(octorokRoom, point));
        EnemyAdjacentWallProbe topDownEscapeProbe =
            wallResolver.ProbeTopDown(
                wallStop,
                ObjectAngle.Left,
                point => BlocksEnemyMovement(octorokRoom, point));
        FailIf(
            startProbe.XBlocked ||
            (stopProbe.Bitset & 0x03) != 0x03 ||
            sideviewEscapeProbe.XBlocked ||
            topDownEscapeProbe.XBlocked,
            "Room 0:74 no longer exposes the `$79.80 -> `$7b.80 source " +
            "knockback stop and leftward walking-probe escape.");

        var sideviewMover = new ValidationMovementCharacter { Position = wallStop };
        var sideviewMovement =
            new EnemyTerrainMovement(sideviewMover, octorokRoom);
        FailIf(
            !sideviewMovement.MoveAtAngle(
                ObjectAngle.Left,
                octorok.Record.SpeedRaw,
                allowHoles: false) ||
            !sideviewMover.Position.IsEqualApprox(
                wallStop + Vector2.Left * 0.5f),
            "The shared side-view adjacent-wall path could not move an " +
            "enemy away from a legal knockback resting position in room 0:74.");

        var wallOctorok = new OctorokCharacter();
        wallOctorok.Initialize(
            ResolveOctorok(database, octorokSource),
            octorokRoom,
            wallBumpStart,
            new OracleRandom());
        // The native state-zero visit publishes HP before staging the
        // fractional wall-bump pose used by this component fixture.
        wallOctorok.UpdateFrame(shieldPlayer.Position);
        wallOctorok.SetStateForValidation(
            OctorokState.Walking,
            walkCounter: 10,
            angle: ObjectAngle.Left);
        FailIf(
            !wallOctorok.TryApplyCollisionBump(
                wallOctorok.CollisionBounds.Grow(1),
                wallBumpStart + Vector2.Left * 16.0f,
                EnemyKnockbackStrength.Normal) ||
            wallOctorok.KnockbackAngle != 0x08,
            "The room 0:74 fractional-wall Octorok did not accept the " +
            "rightward Wooden Shield bump.");
        wallOctorok.UpdateFrame(shieldPlayer.Position);
        wallOctorok.UpdateFrame(shieldPlayer.Position);
        FailIf(
            wallOctorok.KnockbackCounter != 0 ||
            !wallOctorok.Position.IsEqualApprox(wallStop),
            "The room 0:74 Octorok did not stop its Wooden Shield knockback " +
            "at the source side-view wall probes.");
        wallOctorok.UpdateFrame(shieldPlayer.Position);
        FailIf(
            !wallOctorok.Position.IsEqualApprox(
                wallStop + Vector2.Left * 0.5f),
            "The room 0:74 Octorok remained stuck after a Wooden Shield " +
            "bump instead of escaping through top-down adjacent-wall movement.");

        EnemyCombatSourceDescriptor ghini = CombatSource(EnemyId.Ghini, 0x00);
        EnemyCombatSourceDescriptor hardhat = CombatSource(EnemyId.HardhatBeetle, 0x00);
        EnemyCombatSourceDescriptor spark = CombatSource(EnemyId.Spark, 0x00);
        FailIf(
            ghini.ShieldBumpResponse(1) is not null ||
            ghini.ShieldBumpResponse(2) is not null ||
            ghini.ShieldBumpResponse(3) != BumpResponse(0x0f) ||
            hardhat.ShieldBumpResponse(1) != BumpResponse(0x10) ||
            hardhat.ShieldBumpResponse(2) != BumpResponse(0x10) ||
            hardhat.ShieldBumpResponse(3) != BumpResponse(0x10) ||
            spark.ShieldBumpResponse(1) is not null ||
            spark.ShieldBumpResponse(2) is not null ||
            spark.ShieldBumpResponse(3) is not null,
            "Ghini, Hardhat Beetle, or Spark lost its exceptional source " +
            "shield response.");

        shieldPlayer.WarpTo(
            new Vector2(80, 80),
            recordSafe: false);
        shieldPlayer.Face(Vector2I.Right);
        shieldPlayer.UpdateShieldForValidation(
            attackHeld: true,
            itemHeld: false);
        RoomObjectRecord spikedSource =
            EnemyPlacements(database, EnemyId.SpikedBeetle, 0x00)[0];
        OracleRoomData spikedRoom =
            _world.LoadRoom(spikedSource.Group, spikedSource.Room);
        var spikedSounds = new List<int>();
        var spiked = new SpikedBeetleCharacter();
        spiked.Initialize(
            database.ImportedEnemy(EnemyId.SpikedBeetle),
            spikedRoom,
            shieldPlayer.ShieldCollisionBounds.GetCenter(),
            new OracleRandom(),
            spikedSounds.Add);
        spiked.InitializeState();
        var spikedAdapter = new SpikedBeetleRoomEntity(
            spiked,
            database.EnemyHandlers.ResolveHandler(spikedSource)
                .CombatSource(spikedSource, killableEnemyIndex: 1),
            spikedSounds.Add);
        spikedAdapter.HandleLinkContact(shieldPlayer);
        FailIf(
            !spiked.FlipHitPending ||
            spiked.InvincibilityCounter != -0x10 ||
            spiked.KnockbackCounter != 0x08 ||
            shieldPlayer.InvincibilityFrames != -0x08 ||
            shieldPlayer.KnockbackFrames != 0x0b ||
            spikedSounds is not [SoundId.SndBombLand],
            "The custom Spiked Beetle shield-flip path did not apply both " +
            "halves of the Iron Shield's COLLISIONEFFECT_$0f response.");

        octorok.Free();
        sideviewMover.Free();
        wallOctorok.Free();
        spiked.Free();
        shieldPlayer.Free();
        GD.Print(
            "Validated all 92 implemented combat enemy keys against the " +
            "clean-US L1/L2/L3 shield columns, 17 non-combat placed keys, common " +
            "Wooden/Iron enemy-and-Link recoil routing, fractional wall-bump " +
            "escape through side-view and Octorok top-down probes, and " +
            "Ghini/Hardhat/Spark/Spiked Beetle exceptions.");

        static EnemyShieldBumpResponse? BumpResponse(int effect) =>
            effect switch
            {
                0x0f => new EnemyShieldBumpResponse(
                    EnemyKnockbackStrength.Low, 0x08, 0x0b),
                0x10 => new EnemyShieldBumpResponse(
                    EnemyKnockbackStrength.Normal, 0x0f, 0x13),
                0x11 => new EnemyShieldBumpResponse(
                    EnemyKnockbackStrength.High, 0x16, 0x19),
                _ => null
            };

        EnemyCombatSourceDescriptor CombatSource(int id, int subId)
        {
            RoomObjectRecord source = EnemyPlacements(database, id, subId)[0];
            return database.EnemyHandlers.ResolveHandler(source)
                .CombatSource(source, killableEnemyIndex: 1);
        }
    }

    [Godot.IgnoreMember]
    private void ValidateEnemyHazards()
    {
        var database = new EnemyDatabase(AgesGameContent.AssetRoot);
        RoomObjectRecord octorokSource =
            RoomEnemyPlacements(database, 0, 0x74, EnemyId.Octorok, 0x00)[0];
        OctorokRecord record = ResolveOctorok(database, octorokSource);
        EnemyCombatSourceDescriptor octorokCombat =
            database.EnemyHandlers.ResolveHandler(octorokSource)
                .CombatSource(octorokSource, killableEnemyIndex: 0);

        const int waterGroup = 0;
        const int waterRoomId = 0xb8;
        var waterCenter = new Vector2(8, 8);
        OracleRoomData waterRoom = _world.LoadRoom(
            waterGroup, waterRoomId);
        FailIf(
            waterRoom.GetTerrainInfo(
            waterCenter + new Vector2(-1, 5)).Hazard != HazardType.Water,
            "Canonical room 0:b8 position `$00 is not water for enemy hazard validation.");

        var waterEnemy = new OctorokCharacter();
        waterEnemy.Initialize(
            record, waterRoom, waterCenter, new OracleRandom());
        waterEnemy.SetStateForValidation(
            OctorokState.Standing, counter1: 1000);
        var waterAdapter = new OctorokRoomEntity(
            waterEnemy, octorokCombat, _sound.PlaySound, _entities);
        waterEnemy.UpdateFrame(_player.Position);
        FailIf(
            !waterEnemy.IsDead || !waterEnemy.DiedInHazard ||
            waterEnemy.DeathHazard != HazardType.Water ||
            waterEnemy.Visible || waterEnemy.CollisionEnabled ||
            waterEnemy.Position != waterCenter + Vector2.Left,
            "ENEMY_OCTOROK did not use ecom_checkHazards' left-first " +
            "y+$05 probe, one-pixel nudge, and immediate water deletion.");

        var waterSpawns = new List<RoomEntitySpawn>();
        waterAdapter.OnFinished(waterSpawns);
        EnemySplashSpawn waterSplash =
            (waterSpawns.Count == 1
                ? waterSpawns[0] as EnemySplashSpawn
                : null)!;
        FailIf(
            waterSplash is not { Hazard: HazardType.Water } ||
            waterSplash.Position != waterEnemy.Position,
            "A water-deleted enemy did not request INTERAC_SPLASH at its final position.");
        waterEnemy.Free();

        FailIf(
            !TryFindTerrainSample(
            HazardType.Hole,
            out int holeGroup,
            out int holeRoomId,
            out Vector2 holeCenter,
            out _),
            "Could not find a canonical hole for enemy hazard validation.");
        OracleRoomData holeRoom = _world.LoadRoom(
            holeGroup, holeRoomId);
        Vector2 holeEntry = holeCenter + new Vector2(7, -8);
        FailIf(
            holeRoom.GetTerrainInfo(
            holeEntry + new Vector2(-1, 5)).Hazard != HazardType.Hole,
            $"Canonical room {holeGroup:x1}:{holeRoomId:x2} hole entry " +
            "does not satisfy ecom_checkHazards' first probe.");

        var holeEnemy = new OctorokCharacter();
        holeEnemy.Initialize(
            record, holeRoom, holeEntry, new OracleRandom());
        holeEnemy.SetStateForValidation(
            OctorokState.Standing, counter1: 1000);
        var holeAdapter = new OctorokRoomEntity(
            holeEnemy, octorokCombat, _sound.PlaySound, _entities);
        int initialAnimationFrame = holeEnemy.CurrentAnimationFrame;
        int fallSounds =
            _sound.PlayRequestsFor(SoundId.SndFallInHole);

        holeEnemy.UpdateFrame(_player.Position);
        Vector2 pullOrigin = holeEntry + Vector2.Left;
        FailIf(
            holeEnemy.IsDead || !holeEnemy.IsFallingIntoHole ||
            !holeEnemy.DiedInHazard ||
            holeEnemy.DeathHazard != HazardType.Hole ||
            !holeEnemy.Visible || holeEnemy.CollisionEnabled ||
            holeEnemy.Position != pullOrigin ||
            holeEnemy.TakeSwordHit(Vector2.Zero) ||
            _sound.PlayRequestsFor(SoundId.SndFallInHole) !=
                fallSounds,
            "A hole-touching enemy did not remain visible, disable collision, " +
            "clear combat, and defer SND_FALLINHOLE `$59 during its pull.");

        holeEnemy.UpdateFrame(_player.Position);
        FailIf(
            holeEnemy.Position != pullOrigin,
            "Enemy hole pull moved before counter1 reached an eight-update boundary.");
        holeEnemy.UpdateFrame(_player.Position);
        FailIf(
            holeEnemy.CurrentAnimationFrame == initialAnimationFrame,
            "The animated ecom_fallingInHole variant did not subtract three " +
            "from animCounter on every pull update.");
        holeEnemy.UpdateFrame(_player.Position);
        // Execute the same native pull from counter $39, without a sprite
        // animation side effect. Wall clearance determines the signed step.
        var nativePull = new BraceletRom(holeRoom, _player.Position, 0, 0xff);
        nativePull.LoadNativeRoomCollisions(holeRoom);
        const int nativeHoleSlot = 0xd080;
        nativePull[nativeHoleSlot] = 1;
        nativePull[nativeHoleSlot + 6] = 0x39;
        nativePull[nativeHoleSlot + 7] = 0;
        nativePull.Word(nativeHoleSlot + 10, (int)(pullOrigin.Y * 256));
        nativePull.Word(nativeHoleSlot + 12, (int)(pullOrigin.X * 256));
        nativePull.AdvanceAgesEnemyHolePull(nativeHoleSlot);
        var expectedFirstPull = new Vector2(nativePull.Word(nativeHoleSlot + 12) / 256f,
            nativePull.Word(nativeHoleSlot + 10) / 256f);
        FailIf(nativePull[nativeHoleSlot + 6] != 0x38 || holeEnemy.Position != expectedFirstPull,
            $"Enemy hole pull did not apply one signed-8.8 SPEED_80 step when counter1 reached $38. Actual={holeEnemy.Position}, expected={expectedFirstPull}, origin={pullOrigin}, room={holeGroup:x}:{holeRoomId:x2}.");

        for (int update = 5; update <= 59; update++)
            holeEnemy.UpdateFrame(_player.Position);
        FailIf(
            holeEnemy.IsDead || !holeEnemy.IsFallingIntoHole ||
            _sound.PlayRequestsFor(SoundId.SndFallInHole) !=
                fallSounds,
            "Enemy hole pull ended or played SND_FALLINHOLE before update 60.");
        holeEnemy.UpdateFrame(_player.Position);
        FailIf(
            !holeEnemy.IsDead || holeEnemy.Visible ||
            holeEnemy.IsFallingIntoHole,
            "Enemy hole pull did not finish on counter1 update 60.");

        var holeSpawns = new List<RoomEntitySpawn>();
        holeAdapter.OnFinished(holeSpawns);
        FallingDownHoleSpawn falling =
            (holeSpawns.Count == 1
                ? holeSpawns[0] as FallingDownHoleSpawn
                : null)!;
        FailIf(
            falling is null ||
            falling.Position != holeEnemy.Position,
            "Completed enemy hole pull did not request " +
            "INTERAC_FALLDOWNHOLE `$0f:$00 at its final position.");
        FallingDownHoleEffect fallingEffect =
            _entities.Spawn<FallingDownHoleEffect>(falling);
        FailIf(fallingEffect.Visible ||
            _sound.PlayRequestsFor(SoundId.SndFallInHole) != fallSounds,
            "Allocating INTERAC$0f must retain state0 without visibility or sound.");
        fallingEffect.UpdateFrame();
        FailIf(
            fallingEffect.Position !=
                OracleObjectMath.ToPixelPosition(holeEnemy.Position) ||
            _sound.PlayRequestsFor(SoundId.SndFallInHole) !=
                fallSounds + 1,
            "Completed enemy hole pull did not begin its imported falling " +
            "animation and request SND_FALLINHOLE `$59 exactly once.");

        var gel = new GelCharacter();
        gel.Initialize(
            database.ImportedEnemy(EnemyId.Gel), holeRoom, holeEntry, new OracleRandom());
        gel.InitializeStateZero();
        gel.SetStateForValidation(
            GelState.Waiting,
            counter1: 1000,
            animation: 0);
        int gelFrame = gel.CurrentAnimationFrame;
        for (int update = 0; update < 4; update++)
            gel.UpdateFrame(_player.Position, 0x10, false);
        FailIf(
            !gel.IsFallingIntoHole ||
            gel.CurrentAnimationFrame != gelFrame,
            "ENEMY_GEL did not use the no-animation falling-hole variant.");

        gel.Free();
        holeEnemy.Free();
        GD.Print(
            "Validated enemy water splash deletion and 60-update hole pull: " +
            "left-first y+$05 probes, one-pixel nudge, collision suppression, " +
            "SPEED_80/8-update centering, animated and frozen variants, " +
            "INTERAC_SPLASH / INTERAC_FALLDOWNHOLE, and exact sounds.");
    }

    [Godot.IgnoreMember]
    private void ValidateEnemyDamageBlink()
    {
        var database = new EnemyDatabase(AgesGameContent.AssetRoot);
        OctorokRecord record = ResolveOctorok(
            database,
            RoomEnemyPlacements(database, 0, 0x74, EnemyId.Octorok, 0x00)[0]);
        var enemy = new OctorokCharacter();
        enemy.Initialize(
            record,
            _world.LoadRoom(0, 0x74),
            new Vector2(80, 80),
            new OracleRandom());
        enemy.SetStateForValidation(
            OctorokState.Standing,
            counter1: 1000);

        Texture2D normal = enemy.CurrentAnimationTexture;
        Texture2D damage = enemy.Animation.DamageTexture;
        FailIf(
            ReferenceEquals(normal, damage) ||
            normal.GetImage().GetData().SequenceEqual(
                damage.GetImage().GetData()),
            "Typed-sprite ENEMY_OCTOROK did not build a visibly distinct " +
            "OBJ-palette-5 damage texture.");

        enemy.InvincibilityCounter = 9;
        for (int frame = 0; frame <= 8; frame++)
        {
            enemy.SetGlobalFrameCounter(frame);
            enemy.PublishNativeStatusPalette();
            bool expectedDamagePalette = (frame & 4) == 0;
            bool usesDamagePalette =
                ReferenceEquals(enemy.CurrentDrawTexture, damage);
            FailIf(
                usesDamagePalette != expectedDamagePalette,
                $"Enemy damage blink global update {frame} used " +
                $"{(usesDamagePalette ? "damage" : "normal")} palette; " +
                $"expected {(expectedDamagePalette ? "damage" : "normal")}.");
        }

        enemy.InvincibilityCounter = 0;
        FailIf(!ReferenceEquals(enemy.CurrentDrawTexture, damage),
            "Damage palette must be retained until the next native enemy post visit.");
        enemy.PublishNativeStatusPalette();
        FailIf(
            !ReferenceEquals(enemy.CurrentDrawTexture, normal),
            "Enemy damage blink did not restore its normal OBJ palette " +
            "when invincibilityCounter reached zero.");
        enemy.Free();

        GD.Print(
            "Validated typed-sprite enemy damage textures and the global " +
            "wFrameCounter bit-2 OBJ-palette-5 blink/restoration cadence.");
    }

    [Godot.IgnoreMember]
    private void ValidateStalfos()
    {
        var database = new EnemyDatabase(AgesGameContent.AssetRoot);
        List<RoomObjectRecord> stalfosPlacements =
            EnemyPlacements(database, EnemyId.Stalfos, 0x00);
        List<StalfosRecord> room406 =
            RoomEnemyPlacements(database, 4, 0x06, EnemyId.Stalfos, 0x00)
                .Select(source => ResolveStalfos(database, source))
                .ToList();
        FailIf(
            stalfosPlacements.Count != 34 ||
            stalfosPlacements.Sum(source => source.Count) != 37 ||
            RoomEnemyPlacements(database, 4, 0x06, EnemyId.Stalfos, 0x00) is not
            [
                { SubId: 0x00, Y: 0x68, X: 0x68 },
                { SubId: 0x00, Y: 0x68, X: 0x98 }
            ] ||
            room406.Any(record =>
                record.TileBase != 4 || record.Palette != 1 ||
                record.CollisionRadiusY != 6 || record.CollisionRadiusX != 6 ||
                record.DamageQuarters != 2 || record.Health != 2 ||
                record.SpeedRaw != 0x14),
            "Expected 34 ordinary ENEMY_STALFOS subid `$00 room records / 37 instances, " +
            "including room 4:06's two fixed SPEED_80, two-health, half-heart Stalfos.");

        _entities.ClearRecentEnemyDefeats();
        LoadValidationRoom(4, 0x06);
        _player.WarpTo(new Vector2(0x28, 0x28), recordSafe: false);
        List<StalfosCharacter> stalfos = _entities.Entities<StalfosCharacter>();
        FailIf(
            stalfos.Count != 2 ||
            stalfos[0].Position != new Vector2(0x68, 0x68) ||
            stalfos[1].Position != new Vector2(0x98, 0x68) ||
            stalfos.Any(enemy =>
                enemy.State != StalfosState.Uninitialized ||
                enemy.Health != 0 || enemy.Animation.RemainingUpdates != 0),
            "Room 4:06 did not instantiate its two ordinary Stalfos in source order.");

        int randomCalls = _entities.RandomCalls;
        Vector2[] initialPositions = stalfos.Select(enemy => enemy.Position).ToArray();
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            _entities.RandomCalls != randomCalls + 2 ||
            stalfos.Any(enemy =>
                enemy.State != StalfosState.Deciding || enemy.Health != 2),
            "ENEMY_STALFOS state `$00 lost enemyStandardUpdate's one var3d RNG roll per enemy.");
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            _entities.RandomCalls != randomCalls + 6 ||
            stalfos.Any(enemy =>
                enemy.State != StalfosState.Walking ||
                enemy.Counter1 is not (0x20 or 0x30 or 0x40 or 0x50) ||
                enemy.Angle is < 0 or > 0x1f) ||
            stalfos.Where((enemy, index) => enemy.Position != initialPositions[index]).Any(),
            "ENEMY_STALFOS state `$08 did not consume two shared RNG calls per enemy " +
            "and choose a 32/48/64/80-update walk without moving immediately.");

        for (int frame = 0; frame < 3; frame++)
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            stalfos.Any(enemy => enemy.CurrentAnimationFrame != 0),
            "The Stalfos walk animation advanced before four walking updates.");
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            stalfos.Any(enemy => enemy.CurrentAnimationFrame != 1) ||
            stalfos.Where((enemy, index) => enemy.Position == initialPositions[index]).Any(),
            "The Stalfos did not move at SPEED_80 while advancing its four-update walk animation.");

        List<StalfosRecord> room41f =
            RoomEnemyPlacements(database, 4, 0x1f, EnemyId.Stalfos, 0x00)
                .Select(source => ResolveStalfos(database, source))
                .ToList();
        OracleRoomData potRoom = _world.LoadRoom(4, 0x1f);
        FailIf(
            room41f.Count != 4 ||
            potRoom.GetMetatile(new Vector2(136, 96)) != 0x10 ||
            !potRoom.IsSolid(new Vector2(131, 96)) ||
            !potRoom.IsSolid(new Vector2(140, 96)),
            "Room 4:1f did not retain the canonical dungeon-pot `$10 " +
            "collision used by the Stalfos bounce regression.");

        var potStalfos = new StalfosCharacter();
        potStalfos.Initialize(
            room41f[2], potRoom, new Vector2(136, 88),
            new OracleRandom());
        potStalfos.UpdateFrame(Vector2.Zero);
        potStalfos.UpdateFrame(Vector2.Zero);
        var stalfosAngle = typeof(StalfosCharacter).GetField("_angle",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        stalfosAngle.SetValue(potStalfos, 0x16);
        var potApproach = new Vector2(136, 89);
        potStalfos.Position = potApproach;
        potStalfos.UpdateFrame(Vector2.Zero);
        Vector2 expectedPotBounce =
            potApproach + new Vector2(-118, -48) / 256.0f;
        FailIf(
            potStalfos.Angle != 0x1a ||
            !potStalfos.Position.IsEqualApprox(expectedPotBounce),
            $"Room 4:1f ENEMY_STALFOS did not reflect angle `$16 to " +
            $"`$1a before entering dungeon pot `$10 (angle=" +
            $"${potStalfos.Angle:x2}, position={potStalfos.Position}).");
        potStalfos.Free();

        var cornerRandom = new OracleRandom();
        var cornerStalfos = new StalfosCharacter();
        cornerStalfos.Initialize(
            room41f[2], potRoom, new Vector2(136, 88), cornerRandom);
        cornerStalfos.UpdateFrame(Vector2.Zero);
        cornerStalfos.UpdateFrame(Vector2.Zero);
        stalfosAngle.SetValue(cornerStalfos, 0x04);
        var cornerApproach = new Vector2(122, 115);
        cornerStalfos.Position = cornerApproach;
        cornerStalfos.UpdateFrame(Vector2.Zero);
        Vector2 expectedCornerBounce =
            cornerApproach + new Vector2(-90, 90) / 256.0f;
        FailIf(
            cornerStalfos.Angle != 0x14 ||
            !cornerStalfos.Position.IsEqualApprox(expectedCornerBounce),
            $"Room 4:1f ENEMY_STALFOS did not reverse angle `$04 to " +
            $"`$14 at the dungeon-pot L-corner (angle=" +
            $"${cornerStalfos.Angle:x2}, position={cornerStalfos.Position}).");
        cornerStalfos.Free();

        (string Axis, int InitialAngle,
            Vector2 Position, int ReflectedAngle)[] stalfosBoundaryCases =
        [
            ("vertical", 0x00, new Vector2(80, 3), 0x10),
            ("horizontal", 0x08,
                new Vector2(potRoom.Width - 6, 64), 0x18),
            ("corner", 0x04,
                new Vector2(potRoom.Width - 6, 3), 0x14)
        ];
        foreach ((string axis, int initialAngle,
            Vector2 position, int reflectedAngle) in stalfosBoundaryCases)
        {
            var boundaryRandom = new OracleRandom();
            var boundaryStalfos = new StalfosCharacter();
            boundaryStalfos.Initialize(
                room41f[2],
                potRoom,
                new Vector2(80, 64),
                boundaryRandom);
            boundaryStalfos.UpdateFrame(Vector2.Zero);
            boundaryStalfos.UpdateFrame(Vector2.Zero);
            stalfosAngle.SetValue(boundaryStalfos, initialAngle);
            FailIf(
                boundaryStalfos.State != StalfosState.Walking ||
                boundaryStalfos.Angle != initialAngle,
                $"The {axis} Stalfos boundary fixture did not select " +
                $"source angle `${initialAngle:x2}.");
            boundaryStalfos.Position = position;
            boundaryStalfos.UpdateFrame(Vector2.Zero);
            FailIf(
                boundaryStalfos.Angle != reflectedAngle,
                $"Stalfos did not reflect its {axis} boundary contact " +
                $"from `${initialAngle:x2} to `${reflectedAngle:x2}.");
            boundaryStalfos.Free();
        }

        _entities.ClearRecentEnemyDefeats();
        GD.Print("Validated 34 imported ordinary ENEMY_STALFOS records / 37 instances, " +
            "room 4:06 fixed placement, two-call shared-RNG walk selection, " +
            "32/48/64/80-update counters, SPEED_80 wall/hole-aware movement, " +
            "horizontal/vertical/corner cumulative probes, room 4:1f " +
            "dungeon-pot edge/corner bounces, and animation.");
    }

    [Godot.IgnoreMember]
    private void ValidateZolsAndGels()
    {
        var database = new EnemyDatabase(AgesGameContent.AssetRoot);
        List<RoomObjectRecord> zolPlacements =
            EnemyPlacements(database, EnemyId.Zol, 0x00, 0x01);
        List<RoomObjectRecord> gelPlacements =
            EnemyPlacements(database, EnemyId.Gel, 0x00);
        FailIf(
            zolPlacements.Count != 61 ||
            zolPlacements.Sum(source => source.Count) != 79 ||
            gelPlacements.Count != 1 ||
            gelPlacements.Sum(source => source.Count) != 3,
            $"Expected 61 ENEMY_ZOL records / 79 instances and one ENEMY_GEL record / " +
            $"3 instances, got {zolPlacements.Count} / " +
            $"{zolPlacements.Sum(source => source.Count)} and " +
            $"{gelPlacements.Count} / " +
            $"{gelPlacements.Sum(source => source.Count)}.");
        FailIf(
            database.ImportedEnemy(EnemyId.Gel) is not { Id: EnemyId.Gel, SubId: 0x00 } ||
            database.ImportedEnemy(EnemyId.Gel).TileBase != 0 ||
            database.ImportedEnemy(EnemyId.Gel).Palette != 2 || database.ImportedEnemy(EnemyId.Gel).RadiusY != 2 ||
            database.ImportedEnemy(EnemyId.Gel).RadiusX != 2 || database.ImportedEnemy(EnemyId.Gel).DamageQuarters != 2 ||
            database.ImportedEnemy(EnemyId.Gel).Health != 1,
            "ENEMY_GEL did not retain id `$43, tile base 0, palette 2, radius 2x2, " +
            "half-heart damage, and one health.");

        LoadValidationRoom(4, 0xcc);
        FailIf(
            _entities.Entities<ZolCharacter>().Count != 6 ||
            _entities.Entities<ZolCharacter>().FindAll(zol => zol.Record.SubId == 0).Count != 3 ||
            _entities.Entities<ZolCharacter>().FindAll(zol => zol.Record.SubId == 1).Count != 3 ||
            !_entities.Entities<ZolCharacter>().Exists(zol => zol.Position == new Vector2(0x58, 0x78)) ||
            !_entities.Entities<ZolCharacter>().Exists(zol => zol.Position == new Vector2(0x48, 0x98)),
            "Room 4:cc did not preserve its three fixed green and three fixed red Zols.");

        ZolCharacter transitionZol = _entities.Entities<ZolCharacter>()[0];
        int frozenCounter = transitionZol.Counter1;
        OracleRoomData incomingRoom = _world.LoadRoom(4, 0x0b);
        _entities.BeginScreenTransition(4, incomingRoom, Vector2.Left * incomingRoom.Width);
        _entities.AdvanceEntityFrames(1.0, _player);
        FailIf(
            _entities.OutgoingEntities<ZolCharacter>().Count != 6 || _entities.Entities<ZolCharacter>().Count != 0 ||
            _entities.Entities<GelCharacter>().Count != 3 || transitionZol.Counter1 != frozenCounter ||
            !_entities.Entities<GelCharacter>()[0].TransitionDrawOffset.IsEqualApprox(Vector2.Left * incomingRoom.Width),
            "Scrolling did not retain/freeze six outgoing Zols and preload/freeze " +
            "the three direct room 4:0b Gels.");
        _entities.FinishScreenTransition();
        FailIf(
            _entities.OutgoingEntities<ZolCharacter>().Count != 0 ||
            !_entities.Entities<GelCharacter>()[0].TransitionDrawOffset.IsEqualApprox(Vector2.Zero),
            "Zol/Gel transition ownership and offsets were not normalized after scrolling.");

        ImportedEnemyDefinition greenRecord = ResolveZol(
            database,
            RoomEnemyPlacements(database, 4, 0xcc, EnemyId.Zol, 0x00)[0]);
        FailIf(
            greenRecord.Id != 0x34 || greenRecord.Health != 2 ||
            greenRecord.DamageQuarters != 2 || greenRecord.Palette != 0,
            "Green ENEMY_ZOL `$34/`$00 attributes were not imported correctly.");

        var timingZol = new ZolCharacter();
        var timingRandom = new OracleRandom();
        timingZol.Initialize(greenRecord, _world.LoadRoom(4, 0xcc), new Vector2(80, 80), timingRandom);
        timingZol.UpdateFrame(new Vector2(120, 80));
        FailIf(
            timingZol.State != ZolState.GreenHidden,
            "Green Zol woke at the excluded Manhattan distance `$28.");
        timingZol.UpdateFrame(new Vector2(119, 80));
        FailIf(
            timingZol.State != ZolState.GreenEmerging ||
            timingZol.Counter2 != 4 || !timingZol.Visible,
            "Green Zol did not wake inside Manhattan distance `$28 with four hops queued.");
        for (int frame = 0; frame < 32; frame++)
            timingZol.UpdateFrame(new Vector2(119, 80));
        FailIf(
            timingZol.State != ZolState.GreenEmerging ||
            timingZol.AnimationParameter != 1 || timingZol.ZFixed != 0,
            "Green Zol emergence did not reach its terminal animation parameter after 32 updates.");
        for (int frame = 0; frame < 26; frame++)
            timingZol.UpdateFrame(new Vector2(119, 80));
        FailIf(
            timingZol.ZFixed >= 0 || timingZol.State != ZolState.GreenEmerging,
            "Green Zol landed before its 27th gravity update.");
        timingZol.UpdateFrame(new Vector2(119, 80));
        FailIf(
            timingZol.State != ZolState.GreenWaiting ||
            timingZol.Counter1 != 0x30 || !timingZol.CollisionEnabled,
            "Green Zol did not land on gravity update 27 and begin its 48-update wait.");
        for (int frame = 0; frame < 47; frame++)
            timingZol.UpdateFrame(new Vector2(119, 80));
        FailIf(
            timingZol.Counter1 != 1 || timingZol.State != ZolState.GreenWaiting,
            "Green Zol ended its 48-update wait early.");
        timingZol.UpdateFrame(new Vector2(119, 80));
        FailIf(timingZol.State != ZolState.GreenHopping, "Green Zol did not begin its first pursuit hop.");
        for (int frame = 0; frame < 27; frame++)
            timingZol.UpdateFrame(new Vector2(119, 80));
        FailIf(
            timingZol.Counter2 != 3 || timingZol.State != ZolState.GreenWaiting,
            "Green Zol did not consume exactly one of four hops.");
        for (int hop = 0; hop < 3; hop++)
        {
            for (int frame = 0; frame < 48; frame++)
                timingZol.UpdateFrame(new Vector2(119, 80));
            for (int frame = 0; frame < 27; frame++)
                timingZol.UpdateFrame(new Vector2(119, 80));
        }
        FailIf(
            timingZol.State != ZolState.GreenDisappearing ||
            timingZol.Counter2 != 0 || timingZol.CollisionEnabled,
            "Green Zol did not disable collision and disappear after exactly four hops.");
        for (int frame = 0; frame < 40; frame++)
            timingZol.UpdateFrame(new Vector2(119, 80));
        FailIf(
            timingZol.AnimationParameter != 1 ||
            timingZol.State != ZolState.GreenDisappearing,
            "Green Zol disappearance did not reach its terminal parameter after 40 updates.");
        timingZol.UpdateFrame(new Vector2(119, 80));
        for (int frame = 0; frame < 39; frame++)
            timingZol.UpdateFrame(new Vector2(119, 80));
        FailIf(
            timingZol.State != ZolState.GreenGone || timingZol.Counter1 != 1,
            "Green Zol ended its 40-update underground wait early.");
        timingZol.UpdateFrame(new Vector2(119, 80));
        FailIf(
            timingZol.State != ZolState.GreenHidden,
            "Green Zol did not return to its hidden proximity state.");
        timingZol.Free();

        LoadValidationRoom(4, 0xcc);
        ZolCharacter green = _entities.Entities<ZolCharacter>().Find(zol => zol.Record.SubId == 0)!;
        green.SetStateForValidation(
            ZolState.GreenWaiting,
            counter1: 1000,
            animation: 1);
        int greenCount = _entities.Entities<ZolCharacter>().Count;
        _entities.ApplySwordHit(green.CollisionBounds.Grow(1.0f));
        _entities.ResolvePostObjectCollisions(_player);
        FailIf(green.Health != 0 || green.IsDead, "Lethal Zol collision must retain its pending JUST_HIT before death dispatch.");
        _entities.AdvanceEntityFrames(2.0 / 60.0, _player);
        FailIf(
            _entities.Entities<ZolCharacter>().Count != greenCount - 1 ||
            _entities.Entities<EnemyDeathPuffEffect>().Count != 1 ||
            _entities.Entities<EnemyDeathPuffEffect>()[0].EnemyId != 0x34,
            "The level-1 sword did not defeat a surfaced green Zol and " +
            "create its normal `$34 death puff.");

        LoadValidationRoom(4, 0xcc);
        _player.WarpTo(new Vector2(220, 160), recordSafe: false);
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player); // native state0 before a collision can reach the red Zol.
        ZolCharacter red = _entities.Entities<ZolCharacter>().Find(zol => zol.Record.SubId == 1)!;
        Vector2 splitPosition = red.Position;
        int redRoomCount = _entities.Entities<ZolCharacter>().Count;
        int redDeathEvents = 0;
        void RecordRedZolDeath() => redDeathEvents++;
        _entities.EnemyDefeated += RecordRedZolDeath;
        RecentEnemyDefeatsState splitRecentDefeats =
            _entities.CaptureDebugState().RecentEnemyDefeats;
        _sound.ClearPlayRequestAudit();
        _entities.ApplySwordHit(red.CollisionBounds.Grow(1.0f));
        _entities.ResolvePostObjectCollisions(_player);
        FailIf(red.State != ZolState.RedWaiting || red.Health != 1,
            "Red Zol sword collision must write JUST_HIT before its next enemy handler selects splitting.");
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            red.State != ZolState.RedSplitting ||
            _entities.Entities<ZolCharacter>().Count != redRoomCount ||
            _entities.Entities<EnemyDeathPuffEffect>().Count != 0 ||
            _sound.PlayRequestsFor(SoundId.SndKillEnemy) != 0,
            "A sword-hit red Zol did not enter its special split state without a normal death puff.");
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            red.State != ZolState.RedSplitDelay || red.Counter2 != 18 ||
            red.Visible || red.CollisionEnabled || _entities.Entities<KillEnemyPuffEffect>().Count != 1 ||
            _entities.Entities<KillEnemyPuffEffect>()[0].DurationFrames != 22 ||
            _sound.PlayRequestsFor(SoundId.SndKillEnemy) != 1,
            "Red Zol did not create the 22-update INTERAC_KILLENEMYPUFF and begin its 18-update delay.");
        for (int frame = 0; frame < 17; frame++)
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            _entities.Entities<GelCharacter>().Count != 0 || red.Counter2 != 1,
            "Red Zol spawned Gels before split delay update 18.");
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        RecentEnemyDefeatsState afterSplitDefeats =
            _entities.CaptureDebugState().RecentEnemyDefeats;
        FailIf(
            _entities.Entities<ZolCharacter>().Count != redRoomCount - 1 ||
            _entities.Entities<GelCharacter>().Count != 2 ||
            !_entities.Entities<GelCharacter>().Exists(gel => gel.Position == splitPosition + Vector2.Right * 4.0f) ||
            !_entities.Entities<GelCharacter>().Exists(gel => gel.Position == splitPosition + Vector2.Left * 4.0f) ||
            redDeathEvents != 0 ||
            !afterSplitDefeats.KilledEnemies.AsSpan().SequenceEqual(
                splitRecentDefeats.KilledEnemies),
            "Red Zol replacement did not preserve silent deletion, recent-" +
            "defeat state, and two +/-4 X Gels.");
        _entities.AdvanceEntityFrames(4.0 / 60.0, _player);
        FailIf(
            _entities.Entities<KillEnemyPuffEffect>().Count != 0 || _entities.Entities<ItemDropEffect>().Count != 0,
            "INTERAC_KILLENEMYPUFF did not end after 22 updates or incorrectly resolved an item drop.");

        GelCharacter[] splitGels = _entities.Entities<GelCharacter>().ToArray();
        int splitGelRoomEnemyCount = _entities.RoomEnemyCount;
        foreach (var gel in splitGels)
        {
            _entities.ApplySwordHit(gel.CollisionBounds.Grow(1.0f));
            FailIf(gel.NativeHitPending || gel.Health == 0,
                "The Gel sword request must wait for the post-object collision pass.");
            _entities.ResolvePostObjectCollisions(_player);
            FailIf(!gel.NativeHitPending || gel.Health != 0 || gel.IsDead,
                "A one-health Gel must publish lethal JUST_HIT without immediate death.");
        }
        FailIf(_entities.Entities<GelCharacter>().Count != 2 ||
            _entities.Entities<EnemyDeathPuffEffect>().Count != 0 ||
            _entities.RoomEnemyCount != splitGelRoomEnemyCount,
            "Both Gel slots must survive lethal collision until their status visits.");
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(splitGels.Any(gel => gel.NativeHitPending || gel.IsDead) ||
            _entities.Entities<EnemyDeathPuffEffect>().Count != 0,
            "The Gel JUST_HIT visit must precede NO_HEALTH and allocate no death puff.");
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        var puffs = _entities.Entities<EnemyDeathPuffEffect>();
        FailIf(_entities.Entities<GelCharacter>().Count != 0 || puffs.Count != 2 ||
            puffs.Any(puff => puff.EnemyId != 0x43 || puff.ElapsedFrames != 1 || puff.DurationFrames != 20) ||
            _entities.RoomEnemyCount != splitGelRoomEnemyCount ||
            _sound.PlayRequestsFor(SoundId.SndKillEnemy) != 3 || redDeathEvents != 2,
            "The two split Gels must emit independent enemyDie events and allocate counted $43 death puffs on NO_HEALTH.");
        _entities.EnemyDefeated -= RecordRedZolDeath;
        for (int update = 0; update < 18; update++)
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(_entities.Entities<EnemyDeathPuffEffect>().Count != 2 ||
            _entities.RoomEnemyCount != splitGelRoomEnemyCount,
            "Counted Gel death puffs released the room enemy count before their terminal animation update.");
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(_entities.Entities<EnemyDeathPuffEffect>().Count != 0 ||
            _entities.RoomEnemyCount != splitGelRoomEnemyCount - 2,
            "The two counted Gel death puffs did not independently decrement the room enemy count on their terminal update.");

        Vector2 latchPosition = new(180, 140);
        GelCharacter latchGel = _entities.Spawn<GelCharacter>(
            new GelSpawn(latchPosition, "LatchGel"));
        latchGel.InitializeStateZero();
        _player.WarpTo(latchPosition, recordSafe: false);
        _player.RefillHealth();
        int healthBeforeLatch = _player.HealthQuarters;
        StepGameplayUpdates(1, Vector2.Zero);
        FailIf(!latchGel.LinkContactPending || latchGel.IsAttached || _entities.PlayerSwordDisabled,
            "Gel contact must queue attachment without publishing the item restriction during collision.");
        StepGameplayUpdates(1, Vector2.Zero);
        FailIf(
            !latchGel.IsAttached || latchGel.Counter2 != 120 ||
            _player.HealthQuarters != healthBeforeLatch ||
            _entities.PlayerSwordDisabled,
            "Gel stateC must initialize the 120-update latch without damage or a stateD item restriction.");
        StepGameplayUpdates(1, Vector2.Zero);
        FailIf(latchGel.Counter2 != 119 || !_entities.PlayerSwordDisabled,
            "The first Gel stateD update must publish the item restriction.");
        bool GelStopsTranslation() => (_entities.RuntimeState.ReadField("wLinkImmobilized") & 0x20) != 0;
        var movementPhase = GelStopsTranslation();
        var beforeTurn = _player.PrecisePosition;
        StepGameplayUpdates(1, Vector2.Down);
        FailIf(GelStopsTranslation() == movementPhase ||
            movementPhase && (_player.PrecisePosition != beforeTurn || _player.FacingVector != Vector2I.Down),
            "A latched Gel must alternate translation without blocking Link's facing.");
        for (int frame = 0; frame < 117; frame++)
            StepGameplayUpdates(1, Vector2.Zero);
        FailIf(
            !latchGel.IsAttached || latchGel.Counter2 != 1,
            "Gel did not remain attached through latch update 119: " +
            $"state={latchGel.State}, counter2={latchGel.Counter2}, " +
            $"entityFrame={_entities.FrameCounter}.");
        var releaseRandom = new OracleRandom();
        releaseRandom.RestoreState(_random.CaptureState());
        latchGel.UpdateFrame(_player.Position, 0xff, anyButtonJustPressed: false);
        FailIf(
            latchGel.IsAttached || latchGel.State != GelState.Hopping ||
            latchGel.Angle != (releaseRandom.Next().Value & ObjectAngle.Mask) || latchGel.CollisionEnabled ||
            _entities.PlayerSwordDisabled,
            "Gel did not automatically release after 120 updates with hop collision disabled.");
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            latchGel.IsAttached || _entities.PlayerSwordDisabled,
            "A naturally released Gel immediately relatched before completing its hop.");

        Vector2 buttonLatchPosition = new(120, 140);
        GelCharacter buttonGel = _entities.Spawn<GelCharacter>(
            new GelSpawn(buttonLatchPosition, "ButtonReleaseGel"));
        buttonGel.InitializeStateZero();
        _player.WarpTo(buttonLatchPosition, recordSafe: false);
        StepGameplayUpdates(1, Vector2.Zero);
        StepGameplayUpdates(1, Vector2.Zero);
        FailIf(!buttonGel.IsAttached || buttonGel.Counter2 != 120, "Button-release test Gel did not latch.");
        for (int press = 0; press < 30; press++)
            buttonGel.UpdateFrame(_player.Position, 0x10, anyButtonJustPressed: true);
        FailIf(
            !buttonGel.IsAttached || buttonGel.Counter2 != 1,
            "Thirty button presses did not reduce the Gel latch counter to one.");
        buttonGel.UpdateFrame(_player.Position, 0x10, anyButtonJustPressed: false);
        FailIf(
            buttonGel.IsAttached || buttonGel.State != GelState.Hopping ||
            buttonGel.Angle != 0x00 || buttonGel.CollisionEnabled ||
            _entities.PlayerSwordDisabled,
            "Button presses did not release the Gel with collision disabled and hop it away from Link.");
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            buttonGel.IsAttached || _entities.PlayerSwordDisabled,
            "A button-released Gel immediately relatched before completing its hop.");

        _entities.ClearRecentEnemyDefeats();
        LoadValidationRoom(4, 0x08);
        Vector2 holeCenter = new(0x0a * 16 + 8, 0x04 * 16 + 8);
        FailIf(
            _currentRoom.GetTerrainInfo(holeCenter).Hazard !=
            HazardType.Hole,
            "Room 4:08/$4a was not the expected hole for enemy hazard audio validation.");
        _player.WarpTo(new Vector2(0x48, 0x78), recordSafe: false);
        int hazardDeathEvents = 0;
        void RecordHazardDeath() => hazardDeathEvents++;
        _entities.EnemyDefeated += RecordHazardDeath;
        int hazardRoomEnemyCount = _entities.RoomEnemyCount;
        RecentEnemyDefeatsState hazardRecentDefeats =
            _entities.CaptureDebugState().RecentEnemyDefeats;
        GelCharacter holeGel = _entities.Spawn<GelCharacter>(
            new GelSpawn(
                holeCenter,
                "HoleSoundGel",
                KillableEnemyIndex: 1));
        FailIf(
            _entities.RoomEnemyCount != hazardRoomEnemyCount + 1,
            "The counted hazard-validation Gel did not increment the live " +
            "room enemy count.");
        holeGel.InitializeStateZero();
        _sound.ClearPlayRequestAudit();
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            !_entities.Entities<GelCharacter>().Contains(holeGel) ||
            !holeGel.IsFallingIntoHole || !holeGel.Visible ||
            holeGel.CollisionEnabled ||
            _entities.Entities<FallingDownHoleEffect>().Count != 0 ||
            _entities.Entities<EnemyDeathPuffEffect>().Count != 0 ||
            _sound.PlayRequestsFor(SoundId.SndFallInHole) != 0 ||
            _sound.PlayRequestsFor(SoundId.SndKillEnemy) != 0,
            "A Gel entering a hole did not remain visible/collisionless " +
            "and defer its fall interaction and sound during pull update 1.");
        for (int update = 2; update < 20; update++)
            holeGel.UpdateFrame(
                _player.Position,
                _player.NativePlanarAngle,
                anyButtonJustPressed: false);
        FailIf(
            !_entities.Entities<GelCharacter>().Contains(holeGel) ||
            _entities.Entities<FallingDownHoleEffect>().Count != 0 ||
            _sound.PlayRequestsFor(SoundId.SndFallInHole) != 0,
            "The centered Gel completed its eight-update SPEED_80 hole " +
            "pull before the update-20 center check.");
        holeGel.UpdateFrame(
            _player.Position,
            _player.NativePlanarAngle,
            anyButtonJustPressed: false);
        _entities.AdvanceEntityFrames(0.0, _player);
        RecentEnemyDefeatsState afterHazardDefeats =
            _entities.CaptureDebugState().RecentEnemyDefeats;
        FailIf(
            _entities.Entities<GelCharacter>().Contains(holeGel) ||
            _entities.Entities<FallingDownHoleEffect>().Count != 1 ||
            _entities.Entities<EnemyDeathPuffEffect>().Count != 0 ||
            _entities.RoomEnemyCount != hazardRoomEnemyCount ||
            hazardDeathEvents != 0 ||
            !afterHazardDefeats.KilledEnemies.AsSpan().SequenceEqual(
                hazardRecentDefeats.KilledEnemies) ||
            _sound.PlayRequestsFor(SoundId.SndFallInHole) != 0 ||
            _sound.PlayRequestsFor(SoundId.SndKillEnemy) != 0,
            "ecom_decNumEnemiesAndDelete did not remove the centered Gel " +
            "without a recent-defeat mark or Slayer/Maple/Gasha event.");
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(_sound.PlayRequestsFor(SoundId.SndFallInHole) != 1,
            "The removed Gel's INTERAC$0f must request its cue on its first eligible dispatch.");
        _entities.EnemyDefeated -= RecordHazardDeath;

        _player.RefillHealth();
        GD.Print("Validated 61 ENEMY_ZOL records / 79 instances, room 4:cc fixed placements, " +
            "strict `$28 emergence, 32/27/48-update green timing, four-hop disappearance, " +
            "red 18-update splitting with INTERAC_KILLENEMYPUFF/SND_KILLENEMY, +/-4 Gel " +
            "spawning with two independent enemyDie outcomes, counted death-puff transfer, " +
            "centered 20-update hole pull/SND_FALLINHOLE without kill counters, direct " +
            "room Gels, non-damaging 120-update latch/button release, collision-safe hop-off, " +
            "alternating movement suppression, " +
            "sword disabling, combat, drops, and retained/preloaded scrolling.");
    }

    [Godot.IgnoreMember]
    private void ValidateItemDrops()
    {
        var database = new ItemDropDatabase(AgesGameContent.AssetRoot);
        FailIf(
            ItemDropDatabase.SelectionDataSize != 720 ||
            database.EnemyTableRecord(EnemyId.Keese) != 0xae,
            "ENEMY_KEESE `$32 did not retain item-drop record `$ae in the 720-byte selection data.");
        FailIf(
            database.EnemyTableRecord(AgesEnemyId.GiantGhini) != 0xef ||
            database.ChooseDrop(AgesEnemyId.GiantGhini, 0, 0) != ItemDropDatabase.Fairy ||
            database.ChooseDrop(AgesEnemyId.GiantGhini, 0x3f, 0x1f) != ItemDropDatabase.Fairy ||
            database.EnemyTableRecord(AgesEnemyId.PumpkinHead) != 0xff,
            "Boss drop records no longer preserve Giant Ghini `$70 -> `$ef " +
            "(guaranteed fairy) and Pumpkin Head `$78 -> `$ff (no drop).");

        int allowedProbabilityRolls = 0;
        int allowedRoll = -1;
        int deniedRoll = -1;
        for (int roll = 0; roll < 64; roll++)
        {
            if (database.ProbabilityAllows(5, roll))
            {
                allowedProbabilityRolls++;
                if (allowedRoll < 0)
                    allowedRoll = roll;
            }
            else if (deniedRoll < 0)
            {
                deniedRoll = roll;
            }
        }
        FailIf(
            allowedProbabilityRolls != 32 || allowedRoll < 0 || deniedRoll < 0 ||
            database.ChooseDrop(EnemyId.Keese, (byte)deniedRoll, 0).HasValue ||
            database.ChooseDrop(EnemyId.Keese, (byte)allowedRoll, 0) != ItemDropDatabase.Heart,
            "Keese probability set 5 did not preserve its original 32-of-64 drop chance.");

        int hearts = 0;
        int oneRupees = 0;
        int fiveRupees = 0;
        for (int roll = 0; roll < ItemDropDatabase.SetSize; roll++)
        {
            switch (database.DropSetValue(0x0e, roll))
            {
                case ItemDropDatabase.Heart: hearts++; break;
                case ItemDropDatabase.OneRupee: oneRupees++; break;
                case ItemDropDatabase.FiveRupees: fiveRupees++; break;
            }
        }
        FailIf(
            hearts != 16 || oneRupees != 12 || fiveRupees != 4,
            $"Keese drop set `$0e should contain 16 hearts, 12 single rupees, and 4 five-rupee drops; " +
            $"got {hearts}, {oneRupees}, and {fiveRupees}.");

        ValidateInventoryDependentEnemyDrops(database);

        ItemDropDatabaseVisualRecord fairyVisual = database.GetVisual(ItemDropDatabase.Fairy);
        ItemDropDatabaseVisualRecord heartVisual = database.GetVisual(ItemDropDatabase.Heart);
        ItemDropDatabaseVisualRecord oneRupeeVisual = database.GetVisual(ItemDropDatabase.OneRupee);
        ItemDropDatabaseVisualRecord fiveRupeeVisual = database.GetVisual(ItemDropDatabase.FiveRupees);
        ItemDropDatabaseVisualRecord hundredRupeeVisual =
            database.GetVisual(ItemDropDatabase.OneHundredRupeesOrEnemy);
        FailIf(
            fairyVisual.TileBase != 0 || fairyVisual.Palette != 2 ||
            heartVisual.TileBase != 2 || heartVisual.Palette != 5 ||
            oneRupeeVisual.TileBase != 4 || oneRupeeVisual.Palette != 0 ||
            fiveRupeeVisual.TileBase != 6 || fiveRupeeVisual.Palette != 5 ||
            hundredRupeeVisual.TileBase != 8 || hundredRupeeVisual.Palette != 4,
            "Fairy/heart/rupee PART_ITEM_DROP visuals do not match spriteData tile bases " +
            "`$00/`$02/`$04/`$06/`$08.");
        FailIf(
            OracleObjectMovement.Shared.Velocity(0x0a, ObjectAngle.Left) is not
                { YFixed: 0, XFixed: -64 } ||
            OracleObjectMovement.Shared.Velocity(0x28, 0x04) is not
                { YFixed: -181, XFixed: 181 },
            "ITEM_DROP_FAIRY velocities diverged from bank3.objectSpeedTable.");

        var lifecycleRoot = new Node { Name = "ItemDropLifecycleValidation" };
        AddChild(lifecycleRoot);
        using var lifecycleFixture = RoomEntityValidationFixture.ForRoot(
            lifecycleRoot, new() { ItemDrops = database });
        RoomEntityManager lifecycleManager = lifecycleFixture.Manager;
        lifecycleManager.LoadRoom(0, _world.LoadRoom(0, 0x00));
        // this fixture isolates drop RNG from room 0:00's live River Zoras.
        lifecycleManager.Clear();
        _player.WarpTo(new Vector2(140, 120), recordSafe: false);
        for (int defeated = 0; defeated < 5; defeated++)
        {
            lifecycleManager.Spawn<EnemyDeathPuffEffect>(
                new EnemyDeathPuffSpawn(new Vector2(24, 24), EnemyId: EnemyId.Keese));
            for (int frame = 0; frame < 20; frame++)
                lifecycleManager.AdvanceEntityFrames(1.0 / 60.0, _player);
            FailIf(
                lifecycleManager.Entities<EnemyDeathPuffEffect>().Count != 0,
                "A finished Keese death puff was not replaced/deleted by item-drop resolution.");
        }
        FailIf(
            lifecycleManager.Entities<ItemDropEffect>().Count != 1 ||
            lifecycleManager.Entities<ItemDropEffect>()[0].SubId != ItemDropDatabase.FiveRupees ||
            lifecycleManager.Entities<ItemDropEffect>()[0].ElapsedFrames != 0,
            "The deterministic fifth Keese death did not replace its completed puff with ITEM_DROP_5_RUPEES.");
        lifecycleManager.Clear();
        RemoveChild(lifecycleRoot);
        lifecycleRoot.Free();

        LoadValidationRoom(4, 0xcb);
        Vector2 dropPosition = FindOpenItemDropPosition(_currentRoom);
        Vector2 farPosition = dropPosition + Vector2.Right * 40.0f;
        _player.WarpTo(farPosition, recordSafe: false);

        int[] shovelAngles = { 0x00, 0x08, 0x10, 0x18 };
        Vector2[] shovelDirections =
        {
            Vector2.Up, Vector2.Right, Vector2.Down, Vector2.Left
        };
        for (int index = 0; index < shovelAngles.Length; index++)
        {
            var dugUpDrop = new ItemDropEffect();
            dugUpDrop.Initialize(
                _runtimeState, ItemDropDatabase.OneRupee, dropPosition, _currentRoom,
                oneRupeeVisual, shovelAngles[index], dugUp: true);
            dugUpDrop.UpdateFrame(_player, 1);
            FailIf(
                dugUpDrop.State != DropState.Bouncing ||
                dugUpDrop.Speed != 0x19 || dugUpDrop.Angle != shovelAngles[index] ||
                dugUpDrop.PrecisePosition != dropPosition,
                $"Shovel item drop angle ${shovelAngles[index]:x2} did not initialize " +
                "SPEED_a0 without moving during state 0.");
            dugUpDrop.UpdateFrame(_player, 2);
            Vector2 expectedPosition = dropPosition + shovelDirections[index] * 0.625f;
            FailIf(
                dugUpDrop.PrecisePosition != expectedPosition ||
                dugUpDrop.Position != OracleObjectMath.ToPixelPosition(expectedPosition),
                $"Shovel item drop angle ${shovelAngles[index]:x2} did not apply its " +
                "exact SPEED_a0 8.8 displacement on the first bounce update.");
            dugUpDrop.Free();
        }

        var stationaryDrop = new ItemDropEffect();
        stationaryDrop.Initialize(
            _runtimeState, ItemDropDatabase.OneRupee, dropPosition, _currentRoom, oneRupeeVisual);
        stationaryDrop.UpdateFrame(_player, 1);
        stationaryDrop.UpdateFrame(_player, 2);
        FailIf(
            stationaryDrop.Speed != 0 || stationaryDrop.PrecisePosition != dropPosition,
            "An ordinary enemy item drop incorrectly inherited shovel launch velocity.");
        stationaryDrop.Free();

        Vector2 fairyPosition = FindOpenFairyDropPosition(_currentRoom);
        _player.WarpTo(farPosition, recordSafe: false);
        var fairyRandom = new OracleRandom();
        var fairyDrop = new ItemDropEffect();
        fairyDrop.Initialize(
            _runtimeState, ItemDropDatabase.Fairy, fairyPosition, _currentRoom, fairyVisual,
            itemDrops: database, random: fairyRandom);
        fairyDrop.UpdateFrame(_player, 1);
        FailIf(
            fairyRandom.Calls != 3 || fairyDrop.State != DropState.Bouncing ||
            fairyDrop.FairyMovementCounter != 38 || fairyDrop.Speed != 0x0a ||
            fairyDrop.Angle != 0x18 || fairyDrop.FlipX ||
            fairyDrop.PrecisePosition != fairyPosition,
            "ITEM_DROP_FAIRY did not consume three global RNG values and select " +
            "the source counter/SPEED_40/left-angle route during state 0.");
        var rightFacingRandom = new OracleRandom();
        rightFacingRandom.Next();
        var rightFacingFairy = new ItemDropEffect();
        rightFacingFairy.Initialize(
            _runtimeState, ItemDropDatabase.Fairy, fairyPosition, _currentRoom, fairyVisual,
            itemDrops: database, random: rightFacingRandom);
        rightFacingFairy.UpdateFrame(_player, 1);
        Texture2D expectedRightFacingTexture = OracleOamCompositor.BuildOamTexture(
            OracleGraphicsCache.LoadImage(
                AgesGameContent.AssetRoot + "gfx/spr_common_items.png"),
            "8,4,0,32",
            fairyVisual.TileBase,
            fairyVisual.Palette);
        using (Image actualRightFacingImage =
            rightFacingFairy.CurrentTexture.GetImage())
        using (Image expectedRightFacingImage =
            expectedRightFacingTexture.GetImage())
        {
            FailIf(
                !rightFacingFairy.FlipX ||
                rightFacingFairy.Angle != 0x04 ||
                rightFacingFairy.Position != fairyPosition ||
                !actualRightFacingImage.GetData().SequenceEqual(
                    expectedRightFacingImage.GetData()),
                "ITEM_DROP_FAIRY horizontal facing did not XOR OAM flag `$20 " +
                "inside the source `$08,$04 cell without shifting its object position.");
        }
        rightFacingFairy.Free();
        fairyDrop.UpdateFrame(_player, 2);
        FailIf(
            fairyDrop.PrecisePosition != fairyPosition + Vector2.Left * 0.25f ||
            fairyDrop.ZFixed != -0x160 ||
            fairyDrop.SpeedZ != -0x140,
            "ITEM_DROP_FAIRY did not apply its exact SPEED_40 leftward velocity " +
            "and initial speedZ/gravity update on state-1 update 1.");
        for (int frame = 3; frame < 7; frame++)
        {
            fairyDrop.UpdateFrame(_player, frame);
            FailIf(
                fairyDrop.State == DropState.Grounded,
                "ITEM_DROP_FAIRY entered state 2 before zh crossed `$fa.");
        }
        fairyDrop.UpdateFrame(_player, 7);
        FailIf(
            fairyDrop.State != DropState.Grounded ||
            fairyDrop.ZFixed != -0x560 || fairyDrop.SpeedZ != -0xa0 ||
            fairyDrop.Counter != 240 || fairyDrop.CollisionEnabled ||
            fairyDrop.FairyCollisionDelayCounter != 5 ||
            fairyDrop.FairyMovementCounter != 38 ||
            fairyDrop.PrecisePosition != fairyPosition + Vector2.Left * 1.5f,
            "ITEM_DROP_FAIRY did not preserve the low Z byte, clamp zh to `$fa, " +
            "and enter state 2 without the ordinary fall-and-bounce path on update 7.");
        for (int frame = 8; frame <= 16; frame++)
            fairyDrop.UpdateFrame(_player, frame);
        FailIf(
            fairyDrop.CollisionEnabled ||
            fairyDrop.FairyCollisionDelayCounter != 1 ||
            fairyDrop.Counter != 240 ||
            fairyDrop.FairyMovementCounter != 29 ||
            fairyDrop.PrecisePosition != fairyPosition + Vector2.Left * 3.75f,
            "ITEM_DROP_FAIRY enabled collection or lifetime countdown before " +
            "four alternating collision-delay ticks elapsed.");
        fairyDrop.UpdateFrame(_player, 17);
        FailIf(
            !fairyDrop.CollisionEnabled ||
            fairyDrop.FairyCollisionDelayCounter != 0 ||
            fairyDrop.Counter != 239 ||
            fairyDrop.FairyMovementCounter != 28 ||
            fairyDrop.PrecisePosition != fairyPosition + Vector2.Left * 4.0f ||
            fairyRandom.Calls != 3,
            "ITEM_DROP_FAIRY did not enable collision, begin its lifetime, and " +
            "continue the same random route on the fifth alternating delay tick.");
        _player.RefillHealth();
        _player.ApplyDamage(Mathf.Min(8, _player.MaxHealthQuarters - 1));
        int expectedFairyHealth =
            Mathf.Min(_player.MaxHealthQuarters, _player.HealthQuarters + 24);
        _player.WarpTo(fairyDrop.Position, recordSafe: false);
        fairyDrop.UpdateFrame(_player, 18);
        FailIf(
            !fairyDrop.Collected || !fairyDrop.Finished ||
            _player.HealthQuarters != expectedFairyHealth,
            "ITEM_DROP_FAIRY was not collectible on the update after collision " +
            "enabled or did not grant its `$18-quarter heart refill.");
        fairyDrop.Free();
        _player.WarpTo(farPosition, recordSafe: false);

        var bounceDrop = new ItemDropEffect();
        bounceDrop.Initialize(
            _runtimeState, ItemDropDatabase.Heart, dropPosition, _currentRoom, heartVisual);
        bounceDrop.UpdateFrame(_player, 1);
        FailIf(
            bounceDrop.State != DropState.Bouncing ||
            bounceDrop.ZFixed != 0 || bounceDrop.SpeedZ != -0x160,
            "PART_ITEM_DROP did not spend its first update initializing speedZ to -`$160.");
        for (int frame = 2; frame < 36; frame++)
        {
            bounceDrop.UpdateFrame(_player, frame);
            FailIf(
                bounceDrop.State == DropState.Grounded,
                "PART_ITEM_DROP finished bouncing before update 36.");
        }
        bounceDrop.UpdateFrame(_player, 36);
        FailIf(
            bounceDrop.State != DropState.Grounded ||
            // executed PART$01 update36 retains speedZ $00b0 when
            // objectNegateAndHalveSpeedZ returns before its store.
            bounceDrop.ZFixed != 0 || bounceDrop.SpeedZ != 0xb0 ||
            bounceDrop.Counter != 240 || !bounceDrop.CollisionEnabled,
            "PART_ITEM_DROP did not complete its original fixed-point bounce and start counter `$f0 on update 36.");
        bounceDrop.Free();

        int swordRupeesBefore = _player.Rupees;
        ItemDropEffect swordDrop = _entities.Spawn<ItemDropEffect>(
            new ItemDropSpawn(ItemDropDatabase.OneRupee, dropPosition));
        for (int frame = 1; frame <= 36; frame++)
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        _player.WarpTo(
            dropPosition - new Vector2(16, -2),
            recordSafe: false);
        _player.StartSwordAttackForValidation(Vector2.Up);
        Rect2 swordHitbox = _player.GetSwordHitbox();
        FailIf(
            !swordHitbox.Intersects(swordDrop.CollisionBounds) ||
            swordDrop.Collected ||
            swordDrop.State != DropState.Grounded,
            "Could not place Link's initial up-sword arc over a grounded item drop.");
        bool swordReportedEnemyContact = _entities.ApplySwordHit(
            swordHitbox, _player.Position);
        // This fixture advances entity handlers without GameplaySession's
        // collision phase. Run that phase explicitly before the next PART visit.
        _entities.ResolvePostObjectCollisions(_player);
        FailIf(
            swordDrop.Collected || swordDrop.Finished || swordDrop.NativeHealth != 0,
            "The sword must clear PART_ITEM_DROP health without granting the item until the next part update.");
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            !swordDrop.Collected || !swordDrop.Finished ||
            _player.Rupees != swordRupeesBefore + 1 ||
            swordReportedEnemyContact,
            "Sword collision types $04-$0b did not collect PART_ITEM_DROP " +
            "through COLLISIONEFFECT_23 without reporting enemy contact.");
        _player.WarpTo(farPosition, recordSafe: false);

        _player.RefillHealth();
        _player.ApplyDamage(4);
        _statusBar.SynchronizeHealth();
        int heartSoundRequests = _sound.PlayRequestsFor(SoundId.SndGainHeart);
        int displayedHealthBefore = _hud.HealthQuarters;
        var heartDrop = new ItemDropEffect();
        heartDrop.Initialize(
            _runtimeState, ItemDropDatabase.Heart, dropPosition, _currentRoom, heartVisual);
        for (int frame = 1; frame <= 36; frame++)
            heartDrop.UpdateFrame(_player, frame);
        _player.WarpTo(dropPosition, recordSafe: false);
        heartDrop.UpdateFrame(_player, 37);
        FailIf(
            !heartDrop.Collected || !heartDrop.Finished ||
            _player.HealthQuarters != _player.MaxHealthQuarters ||
            _hud.HealthQuarters != displayedHealthBefore ||
            _sound.PlayRequestsFor(SoundId.SndGainHeart) != heartSoundRequests,
            "Collecting ITEM_DROP_HEART did not restore live health immediately while " +
            "leaving wDisplayedHearts and SND_GAINHEART pending.");
        heartDrop.Free();

        var healthDisplayUpdates = new List<int>();
        int previousDisplayedHealth = _hud.HealthQuarters;
        for (int update = 1; update <= 16; update++)
        {
            AdvanceStatusBarUpdates(1);
            if (_hud.HealthQuarters != previousDisplayedHealth)
            {
                healthDisplayUpdates.Add(update);
                previousDisplayedHealth = _hud.HealthQuarters;
            }
        }
        FailIf(
            _hud.HealthQuarters != _player.HealthQuarters ||
            healthDisplayUpdates.Count != 4 ||
            healthDisplayUpdates.Skip(1).Zip(healthDisplayUpdates, (next, prior) => next - prior)
                .Any(interval => interval != 4) ||
            _sound.PlayRequestsFor(SoundId.SndGainHeart) != heartSoundRequests + 1,
            "ITEM_DROP_HEART did not fill one displayed quarter every four updates and " +
            "request SND_GAINHEART `$57 on the completed-heart boundary.");

        _statusBar.SynchronizeHealth();
        heartSoundRequests = _sound.PlayRequestsFor(SoundId.SndGainHeart);
        var fullHealthDrop = new ItemDropEffect();
        fullHealthDrop.Initialize(
            _runtimeState, ItemDropDatabase.Heart, dropPosition, _currentRoom, heartVisual);
        _player.WarpTo(farPosition, recordSafe: false);
        for (int frame = 1; frame <= 36; frame++)
            fullHealthDrop.UpdateFrame(_player, frame);
        _player.WarpTo(dropPosition, recordSafe: false);
        fullHealthDrop.UpdateFrame(_player, 37);
        FailIf(
            !fullHealthDrop.Collected || _player.HealthQuarters != _player.MaxHealthQuarters ||
            _sound.PlayRequestsFor(SoundId.SndGainHeart) != heartSoundRequests + 1,
            "ITEM_DROP_HEART collected at full health did not request SND_GAINHEART `$57 immediately.");
        fullHealthDrop.Free();

        ValidateRupeeItemDrop(oneRupeeVisual, ItemDropDatabase.OneRupee, 1, dropPosition);
        ValidateRupeeItemDrop(fiveRupeeVisual, ItemDropDatabase.FiveRupees, 5, dropPosition);
        ValidateRupeeItemDrop(
            hundredRupeeVisual, ItemDropDatabase.OneHundredRupeesOrEnemy,
            100, dropPosition);
        ValidateRupeeCountDown();
        ValidateCappedRupeeItemDrop(oneRupeeVisual, dropPosition);

        _player.WarpTo(farPosition, recordSafe: false);
        var expiryDrop = new ItemDropEffect();
        expiryDrop.Initialize(
            _runtimeState, ItemDropDatabase.OneRupee, dropPosition, _currentRoom, oneRupeeVisual);
        for (int frame = 1; frame <= 395; frame++)
            expiryDrop.UpdateFrame(_player, frame);
        FailIf(
            expiryDrop.Counter != 60 || !expiryDrop.Visible || expiryDrop.Finished,
            "PART_ITEM_DROP did not retain visibility through countdown value 60.");
        expiryDrop.UpdateFrame(_player, 396);
        expiryDrop.UpdateFrame(_player, 397);
        FailIf(
            expiryDrop.Counter != 59 || expiryDrop.Visible,
            "PART_ITEM_DROP did not begin flickering below counter 60.");
        expiryDrop.UpdateFrame(_player, 398);
        expiryDrop.UpdateFrame(_player, 399);
        FailIf(!expiryDrop.Visible, "PART_ITEM_DROP did not alternate visibility while flickering.");
        for (int frame = 400; frame <= 514; frame++)
            expiryDrop.UpdateFrame(_player, frame);
        FailIf(
            expiryDrop.Finished || expiryDrop.Counter != 1,
            "PART_ITEM_DROP expired before its 240th countdown tick.");
        expiryDrop.UpdateFrame(_player, 515);
        FailIf(
            !expiryDrop.Finished || expiryDrop.Collected,
            "PART_ITEM_DROP did not expire after 240 alternating-frame ticks (480 update span).");
        expiryDrop.Free();

        ItemDropEffect transitionDrop = _entities.Spawn<ItemDropEffect>(
            new ItemDropSpawn(ItemDropDatabase.OneRupee, dropPosition));
        OracleRoomData incomingRoom = _world.LoadRoom(4, 0x39);
        _entities.BeginScreenTransition(4, incomingRoom, Vector2.Left * incomingRoom.Width);
        _entities.AdvanceEntityFrames(1.0, _player);
        FailIf(
            _entities.OutgoingEntities<ItemDropEffect>().Count != 1 ||
            _entities.OutgoingEntities<ItemDropEffect>()[0] != transitionDrop ||
            transitionDrop.ElapsedFrames != 1 || transitionDrop.State == DropState.Initializing,
            $"Scrolling must retain the outgoing PART_ITEM_DROP, admit state zero once and then freeze it. Elapsed={transitionDrop.ElapsedFrames}, state={transitionDrop.State}.");
        _entities.SetScreenTransitionOffsets(
            Vector2.Right * 4.0f,
            Vector2.Left * (incomingRoom.Width - 4.0f));
        FailIf(
            !transitionDrop.TransitionDrawOffset.IsEqualApprox(Vector2.Right * 4.0f),
            "The item drop did not move with its outgoing room.");
        _entities.FinishScreenTransition();
        FailIf(
            _entities.OutgoingEntities<ItemDropEffect>().Count != 0,
            "The outgoing item drop survived completed scrolling.");

        ValidateSideScrollItemDrops(database, oneRupeeVisual, fairyVisual);
        ValidateItemDropWaterSplash(oneRupeeVisual);

        _player.RefillHealth();
        GD.Print("Validated all 144 enemy drop records, Giant Ghini `$ef` guaranteed-fairy " +
            "and Pumpkin Head `$ff` no-drop records, Keese `$ae probability/set data, " +
            "Boomerang Moblin `$0a/set `$06, Arrow Moblin `$0c/set `$0c, Rope `$10/set `$01, " +
            "and Crow `$41/set `$0d live Bomb/all-seed availability with unchanged RNG order, " +
            "capacity caps, and Red/Blue/Gold Joy Ring quantities, " +
            "PART_ITEM_DROP fairy/heart/1/5/100-rupee visuals, exact fairy global-RNG " +
            "movement and in-place OAM facing, z=-6 clamp, delayed collision, `$18 refill, " +
            "shovel SPEED_a0 launch, " +
            "-`$160 fixed-point bounce, side-view state-2 Y gravity/two-probe landing/" +
            "`$b0 deletion and immediate fairy collision, heart `$57 and rupee `$61 pickup sounds, " +
            "sword COLLISIONEFFECT_23 collection without enemy contact, " +
            "ground-height INTERAC_SPLASH/`$87 water disposal, one-per-update rupee display and " +
            "SND_RUPEE `$61 requests including the `$0999 cap, " +
            "240 alternating-frame lifetime ticks, final flicker, and frozen scrolling ownership.");
    }

    private void ValidateInventoryDependentEnemyDrops(ItemDropDatabase database)
    {
        var treasures = new TreasureDatabase(AgesGameContent.AssetRoot);
        var unowned = new InventoryState(treasures);
        var owned = new InventoryState(treasures);
        owned.GiveTreasure(TreasureId.Bombs, 0);
        for (int seed = 0; seed < 5; seed++)
        {
            owned.GiveTreasure(
                TreasureId.EmberSeeds + seed, 0);
        }

        FailIf(
            database.EnemyTableRecord(EnemyId.BoomerangMoblin) != 0x86 ||
            database.EnemyTableRecord(EnemyId.ArrowMoblin) != 0xac ||
            database.EnemyTableRecord(EnemyId.Rope) != 0x81 ||
            database.EnemyTableRecord(EnemyId.Crow) != 0x6d,
            "Inventory-dependent source records changed: Boomerang Moblin `$0a/`$86, " +
            "Arrow Moblin `$0c/`$ac, Rope `$10/`$81, or Crow `$41/`$6d.");

        (int Enemy, byte ProbabilityRoll, byte ItemRoll, int Expected)[] selections =
        [
            (0x0a, 0x00, 0x16, ItemDropDatabase.Bombs),
            (0x0c, 0x01, 0x10, ItemDropDatabase.Bombs),
            (0x10, 0x00, 0x18, ItemDropDatabase.ScentSeeds),
            (0x41, 0x03, 0x10, ItemDropDatabase.MysterySeeds),
            (0x41, 0x03, 0x12, ItemDropDatabase.GaleSeeds),
            (0x41, 0x03, 0x15, ItemDropDatabase.PegasusSeeds),
            (0x41, 0x03, 0x18, ItemDropDatabase.ScentSeeds),
            (0x41, 0x03, 0x1b, ItemDropDatabase.EmberSeeds)
        ];
        foreach ((int enemy, byte probabilityRoll, byte itemRoll, int expected) in selections)
        {
            FailIf(
                database.ChooseDrop(
                    enemy, probabilityRoll, itemRoll, unowned).HasValue ||
                database.ChooseDrop(
                    enemy, probabilityRoll, itemRoll, owned) != expected,
                $"Enemy ${enemy:x2} item roll ${itemRoll:x2} did not suppress " +
                $"unowned PART_ITEM_DROP ${expected:x2} and retain it once owned.");
        }

        var saveOnly = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        var saveOnlyInventory = new InventoryState(treasures, saveOnly);
        saveOnlyInventory.GiveTreasure(TreasureId.Bombs, 0);
        FailIf(
            database.ResolveAvailableDrop(
            ItemDropDatabase.Bombs, inventory: null, saveData: saveOnly) != ItemDropDatabase.Bombs,
            "The shared item-drop availability path lost its save-backed " +
            "TREASURE_BOMBS fallback for placed producers.");

        var unavailableRandom = new OracleRandom();
        var availableRandom = new OracleRandom();
        for (int advance = 0; advance < 10; advance++)
        {
            unavailableRandom.Next();
            availableRandom.Next();
        }
        int unavailableCalls = unavailableRandom.Calls;
        int availableCalls = availableRandom.Calls;
        FailIf(
            database.DecideDrop(EnemyId.BoomerangMoblin, unavailableRandom, unowned).HasValue ||
            unavailableRandom.Calls != unavailableCalls + 2 ||
            database.DecideDrop(EnemyId.BoomerangMoblin, availableRandom, owned) !=
                ItemDropDatabase.Bombs ||
            availableRandom.Calls != availableCalls + 2,
            "Boomerang Moblin `$0a/set `$06 did not consume probability and " +
            "selection RNG before applying the Bomb obtained-bit predicate.");

        ValidateDeathPuffInventoryDrop(database, treasures);
        ValidateInventoryDropQuantities(database, treasures);
    }

    private void ValidateDeathPuffInventoryDrop(
        ItemDropDatabase database,
        TreasureDatabase treasures)
    {
        var targetRandom = new OracleRandom();
        for (int advance = 0; advance < 10; advance++)
            targetRandom.Next();
        OracleRandomState targetState = targetRandom.CaptureState();

        var root = new Node { Name = "InventoryEnemyDropValidation" };
        AddChild(root);
        var save = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        var inventory = new InventoryState(treasures, save);
        var random = new OracleRandom();
        using var fixture = RoomEntityValidationFixture.ForRoot(
            root, new()
            {
                ItemDrops = database,
                Random = random,
                SaveData = save,
                RuntimeState = OracleRuntimeState.CreateInitialized(OracleGame.Ages),
                Inventory = inventory,
                Treasures = treasures
            });
        RoomEntityManager manager = fixture.Manager;
        manager.LoadRoom(0, _world.LoadRoom(0, 0x00));
        // keep the real terrain but isolate the death-puff RNG transaction.
        manager.Clear();
        _player.WarpTo(new Vector2(140, 120), recordSafe: false);

        random.RestoreState(targetState);
        manager.Spawn<EnemyDeathPuffEffect>(
            new EnemyDeathPuffSpawn(new Vector2(24, 24), EnemyId: EnemyId.BoomerangMoblin));
        for (int update = 0; update < 20; update++)
            manager.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            manager.Entities<ItemDropEffect>().Count != 0 ||
            random.Calls != 12,
            "The common death puff did not suppress Boomerang Moblin `$0a's " +
            "selected Bomb after exactly two RNG calls while TREASURE_BOMBS was unowned.");

        inventory.GiveTreasure(TreasureId.Bombs, 0);
        random.RestoreState(targetState);
        manager.Spawn<EnemyDeathPuffEffect>(
            new EnemyDeathPuffSpawn(new Vector2(24, 24), EnemyId: EnemyId.BoomerangMoblin));
        for (int update = 0; update < 20; update++)
            manager.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            manager.Entities<ItemDropEffect>().SingleOrDefault() is not
                { SubId: ItemDropDatabase.Bombs, ElapsedFrames: 0 } ||
            random.Calls != 12,
            "The common death puff did not create Boomerang Moblin `$0a's " +
            "Bomb after exactly two RNG calls once TREASURE_BOMBS was owned.");

        manager.Clear();
        RemoveChild(root);
        root.Free();
    }

    private void ValidateInventoryDropQuantities(
        ItemDropDatabase database,
        TreasureDatabase treasures)
    {
        OracleRoomData room = _world.LoadRoom(4, 0xcb);
        Vector2 position = FindOpenItemDropPosition(room);
        Vector2 farPosition = position.X <= room.Width - 48
            ? position + Vector2.Right * 40
            : position + Vector2.Left * 40;

        InventoryState CreateInventory(
            RingId? ring = null,
            int health = 0x0c,
            int maxHealth = 0x0c)
        {
            OracleSaveData save = OracleSaveData.CreateStandardGame(OracleGame.Ages);
            save.WriteWramByte(AgesWramAddress.wLinkHealth, (byte)health);
            save.WriteWramByte(AgesWramAddress.wLinkMaxHealth, (byte)maxHealth);
            if (ring.HasValue)
            {
                save.WriteWramByte(AgesWramAddress.wRingBoxLevel, 1);
                save.WriteWramByte(AgesWramAddress.wRingBoxContents, (byte)ring.Value);
            }
            var inventory = new InventoryState(treasures, save);
            FailIf(
                ring.HasValue && !inventory.EquipRingAt(0),
                $"Could not equip Joy Ring " +
                $"${(int)ring.GetValueOrDefault():x2} for item-drop validation.");
            return inventory;
        }

        void Collect(InventoryState inventory, int subId)
        {
            var player = new Player();
            player.Initialize(
                new ValidationRingPlayerWorld(), inventory, farPosition,
                new OracleRandom());
            var drop = new ItemDropEffect();
            drop.Initialize(_runtimeState, subId, position, room, database.GetVisual(subId));
            for (int update = 1; update <= 36; update++)
                drop.UpdateFrame(player, update);
            player.WarpTo(position, recordSafe: false);
            drop.UpdateFrame(player, 37);
            FailIf(
                !drop.Collected,
                $"PART_ITEM_DROP ${subId:x2} was not collectible for inventory quantity validation.");
            drop.Free();
            player.Free();
        }

        InventoryState bombs = CreateInventory();
        bombs.GiveTreasure(TreasureId.Bombs, 0);
        Collect(bombs, ItemDropDatabase.Bombs);
        InventoryState goldBombs = CreateInventory(RingId.GoldJoy);
        goldBombs.GiveTreasure(TreasureId.Bombs, 0);
        Collect(goldBombs, ItemDropDatabase.Bombs);
        InventoryState fullBombs = CreateInventory();
        fullBombs.GiveTreasure(TreasureId.Bombs, 0x10);
        Collect(fullBombs, ItemDropDatabase.Bombs);
        FailIf(
            bombs.Bombs != 0x04 || goldBombs.Bombs != 0x08 ||
            fullBombs.Bombs != fullBombs.MaxBombs,
            "ITEM_DROP_BOMBS did not grant 4/Gold-Joy 8 Bombs or retain " +
            "the source capacity cap while remaining collectible.");

        int mysteryTreasure = TreasureId.EmberSeeds + 4;
        InventoryState seeds = CreateInventory();
        seeds.GiveTreasure(mysteryTreasure, 0);
        Collect(seeds, ItemDropDatabase.MysterySeeds);
        InventoryState goldSeeds = CreateInventory(RingId.GoldJoy);
        goldSeeds.GiveTreasure(mysteryTreasure, 0);
        Collect(goldSeeds, ItemDropDatabase.MysterySeeds);
        InventoryState fullSeeds = CreateInventory();
        fullSeeds.GiveTreasure(TreasureId.SeedSatchel, 1);
        fullSeeds.GiveTreasure(mysteryTreasure, 0x20);
        Collect(fullSeeds, ItemDropDatabase.MysterySeeds);
        InventoryState noSatchel = CreateInventory();
        noSatchel.GiveTreasure(mysteryTreasure, 0x20);
        Collect(noSatchel, ItemDropDatabase.MysterySeeds);
        FailIf(
            seeds.MysterySeeds != 0x05 || goldSeeds.MysterySeeds != 0x10 ||
            fullSeeds.MysterySeeds != 0x20 || noSatchel.MysterySeeds != 0x25,
            "Mystery Seed drops must grant 5 seeds (10 with Gold Joy), cap at 20 with a level-one satchel, and grant 25 from 20 at level zero.");

        InventoryState redJoy = CreateInventory(RingId.RedJoy);
        Collect(redJoy, ItemDropDatabase.FiveRupees);
        InventoryState blueJoy = CreateInventory(
            RingId.BlueJoy, health: 0x04, maxHealth: 0x0c);
        Collect(blueJoy, ItemDropDatabase.Heart);
        FailIf(
            redJoy.Rupees != 10 || blueJoy.HealthQuarters != 0x0c,
            "Red Joy did not double a five-Rupee drop to 10 or Blue Joy " +
            "did not double a one-heart drop from 4 to 8 health quarters.");
    }

    private void ValidateRupeeItemDrop(
        ItemDropDatabaseVisualRecord visual,
        int subId,
        int amount,
        Vector2 position)
    {
        if (_player.Rupees + amount > 999)
            _inventory.AddRupees(800 - _player.Rupees);
        _statusBar.SynchronizeRupees();
        int rupeesBefore = _player.Rupees;
        int displayedBefore = _hud.Rupees;
        int soundRequests = _sound.PlayRequestsFor(SoundId.SndRupee);
        _player.WarpTo(position + Vector2.Right * 40.0f, recordSafe: false);
        var drop = new ItemDropEffect();
        var rupeeRandom = new OracleRandom();
        SetDiggingRoll(rupeeRandom, 0xe0);
        drop.Initialize(_runtimeState, subId, position, _currentRoom, visual,
            random: rupeeRandom, spawnEnemy: (_, _, _) =>
                throw new System.InvalidOperationException("Rupee validation selected an enemy."));
        for (int frame = 1; frame <= 36; frame++)
            drop.UpdateFrame(_player, frame);
        _player.WarpTo(position, recordSafe: false);
        drop.UpdateFrame(_player, 37);
        FailIf(
            !drop.Collected || _player.Rupees != Mathf.Min(999, rupeesBefore + amount) ||
            _hud.Rupees != displayedBefore ||
            _sound.PlayRequestsFor(SoundId.SndRupee) != soundRequests,
            $"Collecting PART_ITEM_DROP ${subId:x2} did not update the wallet immediately " +
            "while leaving wDisplayedRupees and SND_RUPEE pending for updateStatusBar_body.");
        for (int update = 1; update <= amount; update++)
        {
            AdvanceStatusBarUpdates(1);
            FailIf(
                _hud.Rupees != displayedBefore + update ||
                _sound.PlayRequestsFor(SoundId.SndRupee) != soundRequests + update,
                $"PART_ITEM_DROP ${subId:x2} rupee display update {update}/{amount} did not " +
                "advance by one and request SND_RUPEE `$61 exactly once.");
        }
        drop.Free();
    }

    [Godot.IgnoreMember]
    private void ValidateRupeeCountDown()
    {
        _statusBar.SynchronizeRupees();
        int displayedBefore = _hud.Rupees;
        int soundRequests = _sound.PlayRequestsFor(SoundId.SndRupee);
        _inventory.AddRupees(-3);
        for (int update = 1; update <= 3; update++)
        {
            AdvanceStatusBarUpdates(1);
            FailIf(
                _hud.Rupees != displayedBefore - update ||
                _sound.PlayRequestsFor(SoundId.SndRupee) != soundRequests + update,
                $"Rupee display countdown update {update}/3 did not subtract one and " +
                "request SND_RUPEE `$61 exactly once.");
        }
        _inventory.AddRupees(3);
        _statusBar.SynchronizeRupees();
    }

    private void ValidateCappedRupeeItemDrop(
        ItemDropDatabaseVisualRecord visual,
        Vector2 position)
    {
        int restoreRupees = _player.Rupees;
        _inventory.AddRupees(999 - restoreRupees);
        _statusBar.SynchronizeRupees();
        int soundRequests = _sound.PlayRequestsFor(SoundId.SndRupee);

        _player.WarpTo(position + Vector2.Right * 40.0f, recordSafe: false);
        var drop = new ItemDropEffect();
        drop.Initialize(_runtimeState, ItemDropDatabase.OneRupee, position, _currentRoom, visual);
        for (int frame = 1; frame <= 36; frame++)
            drop.UpdateFrame(_player, frame);
        _player.WarpTo(position, recordSafe: false);
        drop.UpdateFrame(_player, 37);
        AdvanceStatusBarUpdates(1);
        FailIf(
            !drop.Collected || _player.Rupees != 999 || _hud.Rupees != 999 ||
            _sound.PlayRequestsFor(SoundId.SndRupee) != soundRequests + 1,
            "A PART_ITEM_DROP rupee collected at the `$0999 cap did not retain the cap " +
            "and request the mode `$0e overflow SND_RUPEE `$61 exactly once; got " +
            $"collected={drop.Collected}, wallet={_player.Rupees}, displayed={_hud.Rupees}, " +
            $"sound requests={_sound.PlayRequestsFor(SoundId.SndRupee) - soundRequests}.");
        drop.Free();

        _inventory.AddRupees(restoreRupees - _player.Rupees);
        _statusBar.SynchronizeRupees();
    }

    private void ValidateItemDropWaterSplash(ItemDropDatabaseVisualRecord visual)
    {
        const int group = 0;
        const int room = 0xb8;
        Vector2 waterCenter = new(8, 8);
        Vector2 safePosition = new(40, 8);
        LoadValidationRoom(group, room);
        FailIf(
            _currentRoom.GetTerrainInfo(waterCenter + new Vector2(0, 5)).Hazard !=
            HazardType.Water,
            "Canonical room 0:b8 position `$00 is not water for PART_ITEM_DROP validation.");

        _player.WarpTo(safePosition, recordSafe: false);
        int splashSoundRequests = _sound.PlayRequestsFor(SoundId.SndSplash);
        SplashEffect? priorSplash = _entities.Entities<SplashEffect>().LastOrDefault();
        ItemDropEffect drop = _entities.Spawn<ItemDropEffect>(
            new ItemDropSpawn(ItemDropDatabase.OneRupee, waterCenter));

        for (int update = 1; update <= 23; update++)
        {
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
            FailIf(
                drop.Finished || _entities.Entities<SplashEffect>().LastOrDefault() != priorSplash,
                $"PART_ITEM_DROP created its water splash while still airborne on update {update}.");
        }
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        SplashEffect? splash = _entities.Entities<SplashEffect>().LastOrDefault();
        FailIf(
            !drop.Finished || drop.FinishedHazard != HazardType.Water ||
            _entities.Entities<ItemDropEffect>().Count != 0 || splash is null ||
            ReferenceEquals(splash, priorSplash) || splash.IsLava ||
            splash.Position != waterCenter || splash.DurationFrames != 12 ||
            _sound.PlayRequestsFor(SoundId.SndSplash) != splashSoundRequests + 1,
            $"PART_ITEM_DROP did not become INTERAC_SPLASH with SND_SPLASH `$87 on " +
            $"ground-height update 24 in room {group:x1}:{room:x2}.");
    }

    private void ValidateSideScrollItemDrops(
        ItemDropDatabase database,
        ItemDropDatabaseVisualRecord oneRupeeVisual,
        ItemDropDatabaseVisualRecord fairyVisual)
    {
        OracleRoomData room = _world.LoadRoom(6, 0x29);
        FailIf(
            (room.TilesetFlags & 0x20) == 0,
            "Wing Dungeon room 6:29 lost TILESETFLAG_SIDESCROLL for item-drop validation.");

        Vector2 spawn = FindSideScrollItemDropPosition(room);
        Vector2 farPosition = spawn.X < room.Width / 2.0f
            ? new Vector2(room.Width - 8, 8)
            : new Vector2(8, 8);
        _player.WarpTo(farPosition, recordSafe: false);

        var drop = new ItemDropEffect();
        drop.Initialize(
            _runtimeState, ItemDropDatabase.OneRupee, spawn, room, oneRupeeVisual);
        drop.UpdateFrame(_player, 1);
        FailIf(
            !drop.SideScrolling || drop.State != DropState.Grounded ||
            drop.ZFixed != 0 || drop.SpeedZ != -0x160 ||
            drop.Counter != 240 || !drop.CollisionEnabled ||
            drop.PrecisePosition != spawn,
            "PART_ITEM_DROP in side room 6:29 did not skip state 1, retain zh=0, " +
            "enable collision, and start counter `$f0 during state 0.");

        drop.UpdateFrame(_player, 2);
        FailIf(
            drop.PrecisePosition != spawn + new Vector2(0, -1.375f) ||
            drop.Position != OracleObjectMath.ToPixelPosition(drop.PrecisePosition) ||
            drop.ZFixed != 0 || drop.SpeedZ != -0x140 || drop.Counter != 240,
            "Side-view PART_ITEM_DROP did not apply -`$0160 to its 8.8 Y word " +
            "and then add gravity `$20 on its first state-2 update.");
        drop.UpdateFrame(_player, 3);
        FailIf(
            drop.PrecisePosition != spawn + new Vector2(0, -2.625f) ||
            drop.SpeedZ != -0x120 || drop.Counter != 239,
            "Side-view PART_ITEM_DROP did not retain exact signed 8.8 Y/gravity " +
            "arithmetic while beginning the alternating lifetime countdown.");

        int stableUpdates = 0;
        for (int frame = 4; frame <= 180 && stableUpdates < 2; frame++)
        {
            Vector2 before = drop.PrecisePosition;
            int speedBefore = drop.SpeedZ;
            drop.UpdateFrame(_player, frame);
            FailIf(
                drop.Finished,
                $"Side-view PART_ITEM_DROP fell through room 6:29's floor before " +
                $"landing on update {frame}.");
            stableUpdates = drop.PrecisePosition == before &&
                drop.SpeedZ == speedBefore && drop.SpeedZ >= 0
                    ? stableUpdates + 1
                    : 0;
        }
        int landedY = Mathf.FloorToInt(drop.PrecisePosition.Y) + 6;
        int landedX = Mathf.FloorToInt(drop.PrecisePosition.X);
        FailIf(
            stableUpdates != 2 || drop.PrecisePosition.Y <= spawn.Y ||
            (!room.IsSolid(new Vector2(landedX - 4, landedY)) &&
             !room.IsSolid(new Vector2(landedX + 3, landedY))) ||
            drop.ZFixed != 0,
            "Side-view PART_ITEM_DROP did not stop before movement on its source " +
            "(yh+6,xh-4)/(yh+6,xh+3) allow-holes floor probes.");
        drop.Free();

        var fairyRandom = new OracleRandom();
        var fairy = new ItemDropEffect();
        fairy.Initialize(
            _runtimeState, ItemDropDatabase.Fairy, spawn, room, fairyVisual,
            itemDrops: database, random: fairyRandom);
        fairy.UpdateFrame(_player, 1);
        FailIf(
            fairy.State != DropState.Grounded || !fairy.CollisionEnabled ||
            fairy.Counter != 240 || fairy.ZFixed != 0 ||
            fairy.SpeedZ != -0x160 || fairyRandom.Calls != 3 ||
            fairy.PrecisePosition != spawn,
            "Side-view ITEM_DROP_FAIRY did not enter state 2 with immediate " +
            "collision and its normal three-call movement selection.");
        fairy.UpdateFrame(_player, 2);
        FailIf(
            fairy.PrecisePosition.Y != spawn.Y || fairy.ZFixed != 0 ||
            fairy.SpeedZ != -0x160 || fairy.Counter != 240,
            "Side-view ITEM_DROP_FAIRY incorrectly applied vertical drop gravity " +
            "instead of only its selected roaming velocity.");
        fairy.Free();

        var fallingOut = new ItemDropEffect();
        Vector2 belowRoom = new(spawn.X, 0xb2);
        fallingOut.Initialize(
            _runtimeState, ItemDropDatabase.OneRupee, belowRoom, room, oneRupeeVisual);
        fallingOut.UpdateFrame(_player, 1);
        fallingOut.UpdateFrame(_player, 2);
        FailIf(
            !fallingOut.Finished || fallingOut.Collected ||
            fallingOut.Position.Y != 0xb0,
            "Side-view PART_ITEM_DROP was not deleted after its moving Y high byte " +
            "reached the source `$b0 boundary.");
        fallingOut.Free();
    }

    private static Vector2 FindSideScrollItemDropPosition(OracleRoomData room)
    {
        bool FloorProbe(int x, int y) =>
            room.IsSolid(new Vector2(x - 4, y + 6)) ||
            room.IsSolid(new Vector2(x + 3, y + 6));

        for (int x = 8; x <= room.Width - 8; x += 8)
        for (int y = 32; y <= Math.Min(0x78, room.Height - 48); y += 8)
        {
            bool ascentClear = true;
            for (int sampleY = y - 12; sampleY <= y + 8; sampleY++)
            {
                if (FloorProbe(x, sampleY) ||
                    room.GetTerrainInfo(new Vector2(x, sampleY + 5)).Hazard !=
                        HazardType.None)
                {
                    ascentClear = false;
                    break;
                }
            }
            if (!ascentClear)
                continue;

            int firstFloor = -1;
            int maximumY = Math.Min(y + 56, 0xaf);
            for (int sampleY = y + 9; sampleY <= maximumY; sampleY++)
            {
                if (room.GetTerrainInfo(new Vector2(x, sampleY + 5)).Hazard !=
                    HazardType.None)
                {
                    firstFloor = -1;
                    break;
                }
                if (FloorProbe(x, sampleY))
                {
                    firstFloor = sampleY;
                    break;
                }
            }
            if (firstFloor > y + 8)
                return new Vector2(x, y);
        }

        throw new InvalidOperationException(
            "Wing Dungeon room 6:29 has no clear side-view item-drop fall route.");
    }

    private static Vector2 FindOpenItemDropPosition(OracleRoomData room)
    {
        for (int y = 1; y < room.HeightInTiles - 1; y++)
        for (int x = 1; x < room.WidthInTiles - 1; x++)
        {
            Vector2 point = new(
                x * OracleRoomData.MetatileSize + 8,
                y * OracleRoomData.MetatileSize + 8);
            if (!room.IsSolid(point) &&
                !room.IsSolid(point + new Vector2(0, -5)) &&
                !room.IsSolid(point + new Vector2(4, 0)) &&
                !room.IsSolid(point + new Vector2(0, 4)) &&
                !room.IsSolid(point + new Vector2(-5, 0)) &&
                room.GetTerrainInfo(point).Hazard == HazardType.None)
                return point;
        }
        throw new InvalidOperationException(
            $"Room {room.Group:x1}:{room.Id:x2} has no open item-drop validation position.");
    }

    private static Vector2 FindOpenFairyDropPosition(OracleRoomData room)
    {
        for (int y = 1; y < room.HeightInTiles - 1; y++)
        for (int x = 2; x < room.WidthInTiles - 1; x++)
        {
            Vector2 point = new(
                x * OracleRoomData.MetatileSize + 8,
                y * OracleRoomData.MetatileSize + 8);
            bool routeIsOpen = true;
            for (int xOffset = -16; xOffset <= 0; xOffset++)
            {
                Vector2 sample = point + Vector2.Right * xOffset;
                if (room.IsSolid(sample) ||
                    room.GetTerrainInfo(sample).Hazard != HazardType.None)
                {
                    routeIsOpen = false;
                    break;
                }
            }
            if (routeIsOpen)
                return point;
        }
        throw new InvalidOperationException(
            $"Room {room.Group:x1}:{room.Id:x2} has no open ITEM_DROP_FAIRY validation route.");
    }

    [Godot.IgnoreMember]
    private void ValidateTerrain()
    {
        _dialogue.Close();
        _player.RefillHealth();
        _activeGroup = 0;
        ClearDeactivatedWarp();

        _currentRoom = _world.LoadRoom(_activeGroup, 0xb8);
        _roomView.SetRoom(_currentRoom);
        Vector2 waterSafe = new(40, 8);
        _player.WarpTo(waterSafe);
        _player.WarpTo(new Vector2(8, 8), recordSafe: false);
        FailIf(
            GetTerrainInfo(_player.Position).Hazard != HazardType.Water,
            "Expected room b8/$00 to be water terrain.");

        _currentRoom = _world.LoadRoom(_activeGroup, 0x03);
        _roomView.SetRoom(_currentRoom);
        Vector2 lavaSafe = new(56, 8);
        _player.WarpTo(lavaSafe);
        _player.WarpTo(new Vector2(8, 24), recordSafe: false);
        FailIf(
            GetTerrainInfo(_player.Position).Hazard != HazardType.Lava,
            "Expected room 03/$10 to be lava terrain.");

        FailIf(
            !TryFindTerrainSample(
            HazardType.Hole,
            out int holeGroup,
            out int holeRoom,
            out Vector2 holeCenter,
            out Vector2 holeSafe),
            "Could not find a testable hole terrain tile.");

        _player.RefillHealth();
        _activeGroup = holeGroup;
        ClearDeactivatedWarp();
        _currentRoom = _world.LoadRoom(_activeGroup, holeRoom);
        _roomView.SetRoom(_currentRoom);
        _player.WarpTo(holeSafe);
        Vector2 offCenterHoleEntry = holeCenter + new Vector2(3, -2);
        int beforeHoleHealth = _player.HealthQuarters;
        int fallSoundRequests = _sound.PlayRequestsFor(SoundId.SndLinkFall);
        _player.WarpTo(offCenterHoleEntry, recordSafe: false);
        Vector2 expectedHoleCenter = GetActiveTerrain(_player.Position).TileCenter;
        _player._PhysicsProcess(1.0 / 60.0);
        FailIf(
            !_player.IsPullingIntoHole && !_player.IsFallingInHole,
            $"Room {holeGroup:x1}:{holeRoom:x2} hole terrain did not start Link's pull-in state.");
        FailIf(
            _player.HealthQuarters != beforeHoleHealth,
            "Hole damage was applied before the pull/fall animation finished.");
        FailIf(
            _sound.PlayRequestsFor(SoundId.SndLinkFall) != fallSoundRequests,
            "Hole pull-in played SND_LINK_FALL $65 before the fall began.");

        AdvanceHolePullUntilFall(expectedHoleCenter);
        FailIf(
            _sound.LastPlayRequestForValidation() != SoundId.SndLinkFall ||
            _sound.PlayRequestsFor(SoundId.SndLinkFall) != fallSoundRequests + 1,
            "The fall-in-hole animation did not start exactly one SND_LINK_FALL $65 request.");
        AdvanceHoleFallUntilRespawn(holeSafe);
        FailIf(
            !_player.Visible || _player.Position.DistanceSquaredTo(holeSafe) > 1.0f,
            "Hole terrain did not return Link to the last safe tile.");
        FailIf(
            _player.HealthQuarters != beforeHoleHealth - 2,
            "Hole terrain did not apply half-heart damage after respawn.");
        FailIf(
            _sound.PlayRequestsFor(SoundId.SndLinkFall) != fallSoundRequests + 1,
            "Hole respawn replayed SND_LINK_FALL $65.");

        ValidateLargeRoomHoleCameraRecovery();
        ValidateRoom5b3HoleRespawnWarpDeactivation();
        ValidateRoom01HoleBoundaryCase();
        ValidateLedgeJumping();

        ValidateRoom56TileEdgeSlide();

        GD.Print("Validated water/lava terrain classification, hole fall/respawn with one-pixel " +
            "large-room camera recovery and warp-tile deactivation, exact " +
            "ledge jumps, and original tile-edge sliding.");
    }

    [Godot.IgnoreMember]
    private void ValidateLargeRoomHoleCameraRecovery()
    {
        FailIf(
            !TryFindLargeRoomHoleCameraSample(
                out int group,
                out int room,
                out Vector2 holeCenter,
                out Vector2 safePosition),
            "No top-down large room had an ordinary hole and safe position " +
            "with distinct camera targets.");

        LoadValidationRoom(group, room);
        OracleRoomData data = _currentRoom;
        _player.WarpTo(safePosition);
        _player.WarpTo(holeCenter, recordSafe: false);
        _transitions.ResetCamera();

        Vector2 holeOrigin = CameraOrigin();
        Vector2 safeOrigin = ExpectedCameraOrigin(data, safePosition);
        int expectedRecoveryUpdates = Mathf.Max(
            Mathf.Abs(Mathf.RoundToInt(safeOrigin.X - holeOrigin.X)),
            Mathf.Abs(Mathf.RoundToInt(safeOrigin.Y - holeOrigin.Y)));
        FailIf(
            expectedRecoveryUpdates < 2,
            $"Large-room hole camera setup {group:x1}:{room:x2} did not " +
            $"separate its origins (hole={holeOrigin}, safe={safeOrigin}).");

        _player.TriggerHazard(GetActiveTerrain(_player.Position));
        for (int update = 0;
            update < 120 && !_player.IsFallingInHole;
            update++)
        {
            _player._PhysicsProcess(1.0 / 60.0);
            _transitions.UpdateCamera();
        }
        FailIf(
            !_player.IsFallingInHole || CameraOrigin() != holeOrigin,
            $"Large-room hole {group:x1}:{room:x2}/" +
            $"${data.GetPackedPosition(holeCenter):x2} did not begin its " +
            "fall with a stable camera origin.");

        int fallUpdates = 0;
        while (_player.Position != safePosition && fallUpdates < 80)
        {
            _player._PhysicsProcess(1.0 / 60.0);
            _transitions.UpdateCamera();
            fallUpdates++;
        }

        Vector2 firstRecoveryOrigin = CameraOrigin();
        Vector2 expectedFirstOrigin = new(
            holeOrigin.X + Math.Sign(safeOrigin.X - holeOrigin.X),
            holeOrigin.Y + Math.Sign(safeOrigin.Y - holeOrigin.Y));
        FailIf(
            !_player.IsFallingInHole ||
            _player.Visible ||
            _player.Position != safePosition ||
            firstRecoveryOrigin != expectedFirstOrigin ||
            firstRecoveryOrigin == safeOrigin,
            $"Large-room hole {group:x1}:{room:x2}/" +
            $"${data.GetPackedPosition(holeCenter):x2} did not move the " +
            "camera exactly one pixel toward invisible Link when the local " +
            "respawn coordinates were restored " +
            $"(hole={holeOrigin}, first={firstRecoveryOrigin}, target={safeOrigin}).");

        int recoveryUpdates = 1;
        int cameraArrivalUpdate = firstRecoveryOrigin == safeOrigin ? 1 : 0;
        while (_player.IsFallingInHole && recoveryUpdates < expectedRecoveryUpdates + 12)
        {
            Vector2 previous = CameraOrigin();
            _player._PhysicsProcess(1.0 / 60.0);
            _transitions.UpdateCamera();
            recoveryUpdates++;
            Vector2 expected = previous + new Vector2(Math.Sign(safeOrigin.X - previous.X),
                Math.Sign(safeOrigin.Y - previous.Y));
            FailIf(CameraOrigin() != expected,
                $"Large-room hole camera must move one pixel per axis: {CameraOrigin()}/{expected}.");
            if (CameraOrigin() == safeOrigin && cameraArrivalUpdate == 0) cameraArrivalUpdate = recoveryUpdates;
        }
        // Native camera publishes bit7 on the last moving visit. The next
        // Link visit reloads counter $04, then four stable visits reveal him.
        FailIf(_player.IsFallingInHole || !_player.Visible || CameraOrigin() != safeOrigin ||
            cameraArrivalUpdate != expectedRecoveryUpdates || recoveryUpdates != expectedRecoveryUpdates + 5,
            $"Large-room hole {group:x1}:{room:x2}: camera reached target in {cameraArrivalUpdate}/{expectedRecoveryUpdates}, " +
            $"Link revealed in {recoveryUpdates}/{expectedRecoveryUpdates + 5} updates.");

    }

    [Godot.IgnoreMember]
    private void ValidateRoom5b3HoleRespawnWarpDeactivation()
    {
        const int group = 5;
        const int room = 0xb3;
        const int stairPosition = 0x17;
        Vector2 stair = new(
            (stairPosition & 0x0f) * OracleRoomData.MetatileSize + 8,
            (stairPosition >> 4) * OracleRoomData.MetatileSize + 8);

        LoadValidationRoom(group, room);
        var warps = new WarpDatabase(AgesGameContent.AssetRoot);
        byte stairTile = _currentRoom.GetMetatile(stair);
        FailIf(
            !TryGetResolvedTileWarp(warps,
                group, _currentRoom, stairPosition, stairTile, out Warp stairWarp) ||
            stairWarp.SourcePosition != -1 ||
            stairWarp.SourceTransition != 4 ||
            stairWarp.DestinationGroup != 1 ||
            stairWarp.DestinationRoom != 0x72 ||
            stairWarp.DestinationPosition != 0x14 ||
            stairWarp.DestinationTransition != 1,
            $"Room 5:b3/${stairPosition:x2} did not retain its wildcard " +
            $"stair warp to 1:72/$14 (tile=${stairTile:x2}).");

        Vector2 hole = Vector2.Zero;
        Vector2 offWarp = Vector2.Zero;
        bool foundHole = false;
        bool foundOffWarp = false;
        for (int tileY = 0; tileY < _currentRoom.HeightInTiles; tileY++)
        for (int tileX = 0; tileX < _currentRoom.WidthInTiles; tileX++)
        {
            Vector2 center = new(
                tileX * OracleRoomData.MetatileSize + 8,
                tileY * OracleRoomData.MetatileSize + 8);
            TerrainInfo terrain = _currentRoom.GetTerrainInfo(center);
            if (!foundHole &&
                terrain.Type == TerrainType.Hole &&
                terrain.Hazard == HazardType.Hole &&
                !RoomCollides(_currentRoom, center))
            {
                hole = center;
                foundHole = true;
            }
            if (!foundOffWarp &&
                terrain.Hazard == HazardType.None &&
                !RoomCollides(_currentRoom, center) &&
                !WarpDatabase.For(AgesGameContent.AssetRoot).IsWarpTile(_currentRoom.ActiveCollisions, _currentRoom.GetMetatile(center)))
            {
                offWarp = center;
                foundOffWarp = true;
            }
        }
        FailIf(
            !foundHole || !foundOffWarp,
            "Room 5:b3 did not contain both an ordinary hole and a safe " +
            "non-warp tile for its local-respawn regression.");

        _player.RefillHealth();
        _player.WarpTo(stair);
        _player.WarpTo(hole, recordSafe: false);
        _player.TriggerHazard(GetActiveTerrain(_player.Position));
        AdvanceHolePullUntilFall(hole);
        AdvanceHoleFallUntilRespawn(stair);
        FailIf(
            _transitions.CheckTileWarp(_player) ||
            _transitions.IsTransitioning ||
            _activeGroup != group || _currentRoom.Id != room,
            "Room 5:b3's hole respawn immediately reactivated the stair " +
            "under Link instead of honoring wEnteredWarpPosition.");

        _player.WarpTo(offWarp, recordSafe: false);
        FailIf(
            _transitions.CheckTileWarp(_player),
            "Room 5:b3's safe non-warp tile unexpectedly activated a warp.");
        _player.WarpTo(stair, recordSafe: false);
        FailIf(
            !_transitions.CheckTileWarp(_player),
            "Room 5:b3's stair remained inactive after Link left its tile.");
        for (int update = 0;
            update < 180 && _transitions.IsTransitioning;
            update++)
        {
            UpdateRoomWarpTransition(1.0 / 60.0);
        }
        FailIf(
            _transitions.IsTransitioning ||
            _activeGroup != 1 || _currentRoom.Id != 0x72,
            "Room 5:b3's re-enabled stair did not complete its imported " +
            "warp to room 1:72.");
    }

    private Vector2 CameraOrigin() =>
        -_transitions.WorldToGameplayScreen(Vector2.Zero);

    private static Vector2 ExpectedCameraOrigin(
        OracleRoomData room,
        Vector2 focusPosition) => new(
            Mathf.Clamp(
                Mathf.Floor(focusPosition.X) -
                    OracleRoomData.ViewportWidth / 2.0f,
                0.0f,
                Mathf.Max(
                    0.0f,
                    room.Width - OracleRoomData.ViewportWidth)),
            Mathf.Clamp(
                Mathf.Floor(focusPosition.Y) -
                    OracleRoomData.ViewportHeight / 2.0f,
                0.0f,
                Mathf.Max(
                    0.0f,
                    room.Height - OracleRoomData.ViewportHeight)));


    [Godot.IgnoreMember]
    private void ValidateLedgeJumping()
    {
        OracleRandomValidationSnapshot randomSnapshot =
            CaptureOracleRandomForValidation();
        var ledges = new LedgeJumpDatabase(AgesGameContent.AssetRoot);
        LedgeJumpDirectionRecord up = ledges.Direction(Vector2I.Up);
        LedgeJumpDirectionRecord right = ledges.Direction(Vector2I.Right);
        LedgeJumpDirectionRecord down = ledges.Direction(Vector2I.Down);
        LedgeJumpDirectionRecord left = ledges.Direction(Vector2I.Left);
        FailIf(
            up != new LedgeJumpDirectionRecord(
                ObjectDirection.Up, ObjectAngle.Up, 0xc0, new Vector2I(-3, -4), new Vector2I(2, -4)) ||
            right != new LedgeJumpDirectionRecord(
                ObjectDirection.Right, ObjectAngle.Right, 0x03, new Vector2I(4, 0), new Vector2I(4, 5)) ||
            down != new LedgeJumpDirectionRecord(
                ObjectDirection.Down, ObjectAngle.Down, 0x30, new Vector2I(-3, 8), new Vector2I(2, 8)) ||
            left != new LedgeJumpDirectionRecord(
                ObjectDirection.Left, ObjectAngle.Left, 0x0c, new Vector2I(-5, 0), new Vector2I(-5, 5)) ||
            !ledges.IsCliffTile(0, 0x05, ObjectAngle.Down) ||
            ledges.IsCliffTile(3, 0x05, ObjectAngle.Down) ||
            ledges.IsCliffTile(0, 0x05, ObjectAngle.Right) ||
            !ledges.IsCliffTile(2, 0xc4, ObjectAngle.Right) ||
            !ledges.IsLandableSolidTile(1, 0x0e) ||
            ledges.IsLandableSolidTile(0, 0x0e) ||
            ledges.SpeedRaw(1) != 0x14 ||
            ledges.SpeedRaw(3) != 0x23 ||
            ledges.SpeedRaw(11) != 0x78 ||
            ledges.SpeedRaw(20) != 0x78 ||
            ledges.InitialSpeedZ != -0x1c0 ||
            ledges.TransitionSpeedZ != -0x100 ||
            ledges.Gravity != 0x20 ||
            ledges.JumpSound != SoundId.SndJump ||
            ledges.LandSound != SoundId.SndLand ||
            !ledges.AnimationPhaseDurations.AsSpan().SequenceEqual([9, 9, 6]),
            "Imported ledge collision, probe, speed, physics, sound, or animation data changed.");

        LoadValidationRoom(0, 0x11);
        Vector2 ledgeStart = new(24, 56);
        _player.WarpTo(ledgeStart);
        _player.Face(Vector2I.Right);
        FailIf(
            TryStartTerrainJump(_player, _player.Position, Vector2.Down),
            "A ledge jump ignored the source movement-angle/facing equality check.");
        _player.Face(Vector2I.Down);
        FailIf(
            TryStartTerrainJump(
            _player,
            _player.Position,
            new Vector2(1, 1)),
            "A diagonal movement attempt incorrectly started a ledge jump.");

        int jumpSounds = _sound.PlayRequestsFor(SoundId.SndJump);
        int landSounds = _sound.PlayRequestsFor(SoundId.SndLand);
        FailIf(
            !TryStartTerrainJump(_player, _player.Position, Vector2.Down),
            "Room 0:11's two $64 south-cliff probes did not start a ledge jump.");
        FailIf(
            _player.LedgeJumpPhase != LedgeJumpState.Airborne ||
            _player.LedgeSpeedRaw != 0x23 ||
            _player.LedgeSpeedZ != -0x1c0 ||
            _player.LedgeZ != 0 ||
            _player.LedgeAnimationPhase != 0 ||
            _player.IsGroundedForFloorButton ||
            _player.AcceptsRoomEntityContact ||
            _sound.PlayRequestsFor(SoundId.SndJump) != jumpSounds + 1 ||
            _sound.PlayRequestsFor(SoundId.SndLand) != landSounds,
            "Room 0:11 did not initialize LINK_STATE_JUMPING_DOWN_LEDGE exactly.");

        int healthBeforeContact = _player.HealthQuarters;
        FailIf(
            _player.ApplyEnemyContactDamage(
                ledgeStart,
                2,
                RingDamageSource.Generic) ||
            _player.HealthQuarters != healthBeforeContact,
            "wLinkInAir bit 7 semantics did not suppress room-entity contact.");

        _player._PhysicsProcess(1.0 / 60.0);
        FailIf(
            !_player.PrecisePosition.IsEqualApprox(new Vector2(24, 56.875f)) ||
            _player.Position != new Vector2(24, 56) ||
            _player.LedgeZ != -2 ||
            _player.LedgeSpeedZ != -0x1a0 ||
            _player.LedgeAnimationPhase != 0 ||
            _player.LedgeShadowDrawn !=
                ((_entities.FrameCounter & 1) != 0),
            "The first ledge update lost SPEED_0e0, 8.8 position, Z, or animation timing.");

        _player._PhysicsProcess(7.0 / 60.0);
        FailIf(
            _player.LedgeAnimationPhase != 0,
            "LINK_ANIM_MODE_JUMP did not hold graphics $e4-$e7 for nine updates.");
        _player._PhysicsProcess(1.0 / 60.0);
        FailIf(
            _player.LedgeAnimationPhase != 1,
            "LINK_ANIM_MODE_JUMP did not select graphics $e8-$eb on update 9.");
        _player._PhysicsProcess(9.0 / 60.0);
        FailIf(
            _player.LedgeAnimationPhase != 2,
            "LINK_ANIM_MODE_JUMP did not select graphics $ec-$ef on update 18.");
        _player._PhysicsProcess(6.0 / 60.0);
        FailIf(
            _player.LedgeAnimationPhase != 3,
            "LINK_ANIM_MODE_JUMP did not select terminal graphics $80-$83 on update 24.");
        _player._PhysicsProcess(4.0 / 60.0);
        FailIf(
            _player.LedgeJumpPhase != LedgeJumpState.Airborne ||
            !_player.PrecisePosition.IsEqualApprox(new Vector2(24, 80.5f)) ||
            _player.Position != new Vector2(24, 80) ||
            _player.LedgeZ != -2 ||
            _sound.PlayRequestsFor(SoundId.SndLand) != landSounds,
            "The ledge jump landed before the original 29th airborne update.");
        _player._PhysicsProcess(1.0 / 60.0);
        Vector2 ordinaryLanding = new(24, 81.375f);
        FailIf(
            _player.LedgeJumpPhase != LedgeJumpState.None ||
            !_player.PrecisePosition.IsEqualApprox(ordinaryLanding) ||
            _player.Position != new Vector2(24, 81) ||
            _player.LocalRespawnPosition != ledgeStart ||
            _sound.PlayRequestsFor(SoundId.SndLand) != landSounds + 1 ||
            _sound.LastPlayRequestForValidation() != SoundId.SndLand,
            "The in-room ledge jump did not land on update 29 with SND_LAND $a3.");

        _player.WarpTo(ledgeStart);
        _player.Face(Vector2I.Down);
        FailIf(
            !TryStartTerrainJump(_player, _player.Position, Vector2.Down),
            "The deterministic long-frame ledge replay did not start.");
        _player._PhysicsProcess(29.0 / 60.0);
        FailIf(
            _player.LedgeJumpPhase != LedgeJumpState.None ||
            !_player.PrecisePosition.IsEqualApprox(ordinaryLanding),
            "A long rendered update changed the ledge jump's 60-update boundaries.");

        Vector2 breakableLandingCenter = new(24, 88);
        byte originalLandingTile =
            _currentRoom.GetMetatile(breakableLandingCenter);
        _currentRoom.SetPositionTileAndCollision(
            breakableLandingCenter,
            0xc3,
            null,
            (long)_animationTicks);
        int rockDebrisBefore =
            _entities.Entities<RockDebrisEffect>().Count;
        _player.WarpTo(ledgeStart);
        _player.Face(Vector2I.Down);
        FailIf(
            !TryStartTerrainJump(_player, _player.Position, Vector2.Down) ||
            _player.LedgeSpeedRaw != 0x23,
            "Source $05 breakable tile $c3 was not accepted as a ledge landing.");
        _player._PhysicsProcess(29.0 / 60.0);
        FailIf(
            _currentRoom.GetMetatile(breakableLandingCenter) != 0x3a ||
            _entities.Entities<RockDebrisEffect>().Count !=
                rockDebrisBefore + 1,
            "Landing did not break tile $c3 through BREAKABLETILESOURCE_LANDED $05.");
        _currentRoom.SetPositionTileAndCollision(
            breakableLandingCenter,
            originalLandingTile,
            null,
            (long)_animationTicks);

        LoadValidationRoom(0, 0x00);
        Vector2 transitionStart = new(80, 120);
        _player.WarpTo(transitionStart);
        _player.Face(Vector2I.Down);
        jumpSounds = _sound.PlayRequestsFor(SoundId.SndJump);
        landSounds = _sound.PlayRequestsFor(SoundId.SndLand);
        FailIf(
            !TryStartTerrainJump(_player, _player.Position, Vector2.Down) ||
            _player.LedgeJumpPhase != LedgeJumpState.AirborneBeforeScroll ||
            _player.LedgeSpeedRaw != 0 ||
            _player.LedgeSpeedZ != -0x100 ||
            _player.LedgeZ != -1 ||
            _player.PrecisePosition != new Vector2(80, 121) ||
            _player.LedgeShadowDrawn ||
            _sound.PlayRequestsFor(SoundId.SndJump) != jumpSounds + 1,
            "Room 0:00 did not initialize the source's down-cliff screen-transition branch.");

        _player._PhysicsProcess(17.0 / 60.0);
        FailIf(
            _player.LedgeJumpPhase != LedgeJumpState.AirborneBeforeScroll ||
            _player.LedgeZ != -1 ||
            _player.LedgeSpeedZ != 0x120 ||
            _scrollTransitionActive,
            "The transition ledge did not preserve its 18-update pre-scroll fall.");
        _player._PhysicsProcess(1.0 / 60.0);
        FailIf(_runtimeState.ReadField("wScreenTransitionDirection") != 0x82 || _scrollTransitionActive,
            "The component ledge update must publish $82 before the later object-tail consumer.");
        _transitions.CheckRoomExit(_player);
        FailIf(
            _player.LedgeJumpPhase != LedgeJumpState.WaitingForScroll ||
            !_scrollTransitionActive ||
            _player.NativeNormalStateForInteraction || !_player.NativeInAirForInteraction ||
            _scrollTransitionDirection != Vector2I.Down ||
            _scrollTransitionFrames != 32 ||
            _currentRoom.Group != 0 ||
            _currentRoom.Id != 0x10,
            "The ledge landing did not force source transition $82 into room 0:10.");

        Vector2 waitingPosition = _player.PrecisePosition;
        int waitingAnimation = _player.LedgeAnimationPhase;
        _player._PhysicsProcess(10.0 / 60.0);
        FailIf(
            _player.PrecisePosition != waitingPosition ||
            _player.LedgeAnimationPhase != waitingAnimation ||
            _player.LedgeJumpPhase != LedgeJumpState.WaitingForScroll,
            "Link's ledge state advanced while wScrollMode froze destination gameplay.");

        for (int frame = 0; frame < 38; frame++)
            UpdateScrollingTransition(1.0 / 60.0);
        FailIf(
            !_scrollTransitionActive ||
            _player.LedgeJumpPhase != LedgeJumpState.WaitingForScroll,
            "The ledge scroll ended before setup, 32 motion updates, and cleanup completed.");
        UpdateScrollingTransition(1.0 / 60.0);
        FailIf(_scrollTransitionActive || _player.LedgeJumpPhase != LedgeJumpState.LandingSetupAfterScroll ||
            _player.PrecisePosition != new Vector2(80, 9) || _player.LedgeZ != 0,
            "Finishing the scroll must retain Link at the edge until the next object update.");
        _player._PhysicsProcess(1.0 / 60.0);
        FailIf(
            _scrollTransitionActive ||
            _player.LedgeJumpPhase != LedgeJumpState.AirborneAfterScroll ||
            _player.PrecisePosition != new Vector2(80, 22) ||
            _player.NativeNormalStateForInteraction || !_player.NativeInAirForInteraction ||
            _player.LedgeZ != -13 ||
            _player.LedgeSpeedZ != 0x120 ||
            _player.LedgeSpeedRaw != 0 ||
            _player.LedgeAnimationPhase != 1 ||
            _player.LocalRespawnPosition != transitionStart ||
            _player.AcceptsRoomEntityContact ||
            _player.LedgeShadowDrawn !=
                ((_entities.FrameCounter & 1) != 0),
            "The destination room did not resume the retained Z, speed, animation, and landing scan.");

        _player._PhysicsProcess(8.0 / 60.0);
        FailIf(
            _player.LedgeJumpPhase != LedgeJumpState.AirborneAfterScroll ||
            _player.PrecisePosition != new Vector2(80, 22) ||
            _player.LedgeZ != -1 ||
            _player.LedgeSpeedZ != 0x220 ||
            _player.LedgeAnimationPhase != 3 ||
            _player.LocalRespawnPosition != transitionStart ||
            _sound.PlayRequestsFor(SoundId.SndLand) != landSounds,
            "The post-scroll ledge fall landed before its ninth retained-speed update.");
        _player._PhysicsProcess(1.0 / 60.0);
        FailIf(
            _player.LedgeJumpPhase != LedgeJumpState.None ||
            _player.PrecisePosition != new Vector2(80, 22) ||
            _player.LocalRespawnPosition != new Vector2(80, 22) ||
            _sound.PlayRequestsFor(SoundId.SndLand) != landSounds + 1 ||
            _sound.LastPlayRequestForValidation() != SoundId.SndLand,
            "The post-scroll ledge fall did not land, update local respawn, and play SND_LAND.");
        RestoreOracleRandomForValidation(randomSnapshot);
    }

    private OracleRandomValidationSnapshot CaptureOracleRandomForValidation()
    {
        OracleRandomState state = _random.CaptureState();
        return new OracleRandomValidationSnapshot(
            state.Rng1, state.Rng2, state.PlacementBuffer, state.PlacementIndex,
            state.PlacementBufferReady, state.Calls, state.LastResult);
    }

    private void RestoreOracleRandomForValidation(
        OracleRandomValidationSnapshot snapshot)
    {
        _random.RestoreState(new(snapshot.Rng1, snapshot.Rng2,
            snapshot.PlacementBuffer, snapshot.PlacementIndex,
            snapshot.PlacementBufferReady, snapshot.Calls, snapshot.LastResult));
    }

    [Godot.IgnoreMember]
    private void ValidateRoom56TileEdgeSlide()
    {
        _activeGroup = 0;
        _currentRoom = _world.LoadRoom(_activeGroup, 0x56);
        _roomView.SetRoom(_currentRoom);
        RefreshRoomObjects();

        // the left end of bridge metatiles $1d/$1e starts at x=$30. These two
        // positions reproduce approaching its upper and lower rails from the
        // west, including the lower corner shown in the reported stuck case.
        ValidateBridgeSlidePath(new Vector2(44, 62), expectUp: true);
        ValidateBridgeSlidePath(new Vector2(44, 92), expectUp: false);

        // a fractional fixed-point remainder is possible when Link walks onto
        // the bridge after moving over slower terrain. At y=70.5 the upper
        // rail correctly blocks another upward step, while the original yh
        // coordinate (and therefore the rendered sprite) remains row 70.
        Vector2 fractionalStop = new(56, 70.5f);
        FailIf(
            _collision.ResolveMovement(
            fractionalStop, Vector2.Up, allowWallSlide: true) != Vector2.Zero,
            "Room 0:56's upper bridge rail did not block the fractional direct approach.");

        _player.WarpTo(fractionalStop, recordSafe: false);
        FailIf(
            _player.Position != new Vector2(56, 70),
            "Link's fixed-point bridge position was rounded instead of rendered from yh/xh.");
    }

    [Godot.IgnoreMember]
    private void ValidateBridgeSlidePath(Vector2 start, bool expectUp)
    {
        Vector2 position = start;
        bool deflected = false;
        for (int frame = 0; frame < 16; frame++)
        {
            Vector2 resolved = _collision.ResolveMovement(
                position, Vector2.Right, allowWallSlide: true);
            FailIf(resolved == Vector2.Zero, $"Room 0:56 bridge slide became stuck at {position}.");
            deflected |= expectUp ? resolved.Y < 0.0f : resolved.Y > 0.0f;
            position += resolved;
        }

        Vector2 expected = start + new Vector2(12.0f, expectUp ? -4.0f : 4.0f);
        FailIf(
            !deflected || position.DistanceSquaredTo(expected) > 0.01f,
            $"Room 0:56 bridge did not apply the symmetric four-frame " +
            $"{(expectUp ? "upward" : "downward")} deflection; " +
            $"start={start}, expected={expected}, end={position}.");
    }

    [Godot.IgnoreMember]
    private void ValidateRoom01HoleBoundaryCase()
    {
        _activeGroup = 0;
        ClearDeactivatedWarp();
        _currentRoom = _world.LoadRoom(_activeGroup, 0x01);
        _roomView.SetRoom(_currentRoom);

        FailIf(
            !TryFindHoleWithSafeNeighbor(_currentRoom, out Vector2 holeCenter, out Vector2 safePosition),
            "Room 0:01 did not have a testable hole with a safe neighbor.");

        _player.RefillHealth();
        _player.WarpTo(safePosition);
        int beforeHealth = _player.HealthQuarters;

        float tileTop = Mathf.FloorToInt(holeCenter.Y / OracleRoomData.MetatileSize) *
            OracleRoomData.MetatileSize;
        Vector2 boundaryEntry = new(holeCenter.X, tileTop - 5.0f + 0.6f);
        _player.WarpTo(boundaryEntry, recordSafe: false);
        Vector2 expectedCenter = GetActiveTerrain(_player.Position).TileCenter;
        FailIf(
            expectedCenter.DistanceSquaredTo(holeCenter) > 1.0f,
            "Room 0:01 boundary setup did not sample the hole tile.");

        _player._PhysicsProcess(1.0 / 60.0);
        FailIf(
            !_player.IsPullingIntoHole && !_player.IsFallingInHole,
            "Room 0:01 boundary hole entry did not start the pull-in state.");

        AdvanceHolePullUntilFall(holeCenter);
        AdvanceHoleFallUntilRespawn(safePosition);
        FailIf(_player.IsFallingInHole, "Room 0:01 boundary hole fall did not complete.");
        FailIf(
            _player.Position.DistanceSquaredTo(safePosition) > 1.0f,
            "Room 0:01 hole respawn did not return to the room entry anchor.");
        FailIf(
            _player.HealthQuarters != beforeHealth - 2,
            "Room 0:01 hole fall did not apply half-heart damage.");
    }

    private void AdvanceHolePullUntilFall(Vector2 expectedCenter)
    {
        int fallSounds = _sound.PlayRequestsFor(SoundId.SndLinkFall);
        for (int i = 0; i < 120 && !_player.IsFallingInHole; i++)
            _player._PhysicsProcess(1.0 / 60.0);

        FailIf(!_player.IsFallingInHole, "Hole pull-in did not transition to the fall animation.");
        FailIf(_sound.PlayRequestsFor(SoundId.SndLinkFall) != fallSounds,
            "linkPullIntoHole played the fall sound before state02 initialization.");
        // linkPullIntoHole only selects state02. Centering and SND_LINK_FALL
        // belong to substate0 on the following update.
        _player._PhysicsProcess(1.0 / 60.0);
        FailIf(
            _player.PrecisePosition != expectedCenter ||
            _sound.PlayRequestsFor(SoundId.SndLinkFall) != fallSounds + 1,
            "Hole pull-in did not center Link on the sampled hole tile.");
    }

    private void AdvanceHoleFallUntilRespawn(Vector2 expectedRespawn)
    {
        for (int i = 0; i < 80 && _player.IsFallingInHole; i++)
            _player._PhysicsProcess(1.0 / 60.0);

        FailIf(_player.IsFallingInHole, "The falling-in-hole animation did not finish.");
        FailIf(
            _player.Position.DistanceSquaredTo(expectedRespawn) > 1.0f,
            "Hole terrain did not return Link to the stored respawn anchor.");
    }

    private static bool TryFindHoleWithSafeNeighbor(
        OracleRoomData room,
        out Vector2 holeCenter,
        out Vector2 safePosition)
    {
        for (int tileY = 1; tileY < room.HeightInTiles; tileY++)
        for (int tileX = 0; tileX < room.WidthInTiles; tileX++)
        {
            Vector2 center = new(
                tileX * OracleRoomData.MetatileSize + 8,
                tileY * OracleRoomData.MetatileSize + 8);
            TerrainInfo terrain = room.GetTerrainInfo(center);
            if (terrain.Hazard != HazardType.Hole)
                continue;

            foreach (Vector2I direction in new[] { Vector2I.Left, Vector2I.Right, Vector2I.Up, Vector2I.Down })
            {
                Vector2 candidate = center + (Vector2)direction * OracleRoomData.MetatileSize;
                if (candidate.X < 0 || candidate.X >= room.Width ||
                    candidate.Y < 0 || candidate.Y >= room.Height)
                {
                    continue;
                }

                TerrainInfo safeTerrain = room.GetTerrainInfo(candidate);
                if (safeTerrain.Hazard == HazardType.None &&
                    !RoomCollides(room, candidate))
                {
                    holeCenter = center;
                    safePosition = candidate;
                    return true;
                }
            }
        }

        holeCenter = Vector2.Zero;
        safePosition = Vector2.Zero;
        return false;
    }

    private bool TryFindTerrainSample(
        HazardType hazard,
        out int group,
        out int room,
        out Vector2 hazardCenter,
        out Vector2 safePosition)
    {
        for (int candidateGroup = 0; candidateGroup <= 5; candidateGroup++)
        for (int candidateRoom = 0; candidateRoom <= 0xff; candidateRoom++)
        {
            if (!_world.HasRoom(candidateGroup, candidateRoom))
                continue;

            OracleRoomData data = _world.LoadRoom(candidateGroup, candidateRoom);
            Vector2? safe = null;
            Vector2? target = null;

            for (int tileY = 0; tileY < data.HeightInTiles; tileY++)
            for (int tileX = 0; tileX < data.WidthInTiles; tileX++)
            {
                Vector2 center = new(
                    tileX * OracleRoomData.MetatileSize + 8,
                    tileY * OracleRoomData.MetatileSize + 8);
                TerrainInfo terrain = data.GetTerrainInfo(center);

                if (terrain.Hazard == HazardType.None &&
                    safe == null &&
                    !RoomCollides(data, center))
                {
                    safe = center;
                }
                if (terrain.Hazard == hazard &&
                    terrain.Type == TerrainType.Hole &&
                    !RoomCollides(data, center))
                {
                    target = center;
                }
            }

            if (safe != null && target != null)
            {
                group = candidateGroup;
                room = candidateRoom;
                hazardCenter = target.Value;
                safePosition = safe.Value;
                return true;
            }
        }

        group = -1;
        room = -1;
        hazardCenter = Vector2.Zero;
        safePosition = Vector2.Zero;
        return false;
    }

    private bool TryFindLargeRoomHoleCameraSample(
        out int group,
        out int room,
        out Vector2 holeCenter,
        out Vector2 safePosition)
    {
        for (int candidateGroup = 4; candidateGroup <= 5; candidateGroup++)
        for (int candidateRoom = 0; candidateRoom <= 0xff; candidateRoom++)
        {
            if (!_world.HasRoom(candidateGroup, candidateRoom))
                continue;

            OracleRoomData data =
                _world.LoadRoom(candidateGroup, candidateRoom);
            if ((data.TilesetFlags & 0x20) != 0)
                continue;

            var holes = new List<Vector2>();
            var safePositions = new List<Vector2>();
            for (int tileY = 0; tileY < data.HeightInTiles; tileY++)
            for (int tileX = 0; tileX < data.WidthInTiles; tileX++)
            {
                Vector2 center = new(
                    tileX * OracleRoomData.MetatileSize + 8,
                    tileY * OracleRoomData.MetatileSize + 8);
                TerrainInfo terrain = data.GetTerrainInfo(center);
                if (terrain.Type == TerrainType.Hole &&
                    terrain.Hazard == HazardType.Hole &&
                    !RoomCollides(data, center))
                {
                    holes.Add(center);
                }
                else if (terrain.Hazard == HazardType.None &&
                    !RoomCollides(data, center))
                {
                    safePositions.Add(center);
                }
            }

            foreach (Vector2 candidateHole in holes)
            foreach (Vector2 candidateSafe in safePositions)
            {
                Vector2 holeOrigin =
                    ExpectedCameraOrigin(data, candidateHole);
                Vector2 safeOrigin =
                    ExpectedCameraOrigin(data, candidateSafe);
                if (Mathf.Max(
                        Mathf.Abs(safeOrigin.X - holeOrigin.X),
                        Mathf.Abs(safeOrigin.Y - holeOrigin.Y)) < 16.0f)
                {
                    continue;
                }

                group = candidateGroup;
                room = candidateRoom;
                holeCenter = candidateHole;
                safePosition = candidateSafe;
                return true;
            }
        }

        group = -1;
        room = -1;
        holeCenter = Vector2.Zero;
        safePosition = Vector2.Zero;
        return false;
    }

    private static bool RoomCollides(OracleRoomData room, Vector2 playerPosition)
    {
        foreach (Vector2 offset in new[]
        {
            new Vector2(-5, -2), new Vector2(5, -2),
            new Vector2(-5, 5), new Vector2(5, 5)
        })
        {
            Vector2 sample = playerPosition + offset;
            if (sample.X < 0 || sample.X >= room.Width ||
                sample.Y < 0 || sample.Y >= room.Height ||
                room.IsSolid(sample))
            {
                return true;
            }
        }
        return false;
    }
}

internal readonly record struct OracleRandomValidationSnapshot(
    byte Rng1,
    byte Rng2,
    byte[] PlacementBuffer,
    byte PlacementIndex,
    bool PlacementBufferReady,
    int Calls,
    OracleRandomResult LastResult);

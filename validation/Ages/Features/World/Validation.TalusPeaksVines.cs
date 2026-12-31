
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateTalusPeaksVines()
    {
        // roomSpecificTileChanges.s:$21/$22 dispatch to 0:61/0:51.
        // Both inspect wVinePositions+$01, not room flags or two sprouts.
        const int address = 0xc8f1;
        var enemies = new EnemyDatabase(AgesGameContent.AssetRoot);
        FailIf(enemies.GetRoomObjects(1, 0x61) is not
            [{ Kind: RoomObjectKind.FixedEnemy, Id: 0x62, SubId: 0x01, Order: 0 }],
            "Room 1:61 lost its sole source-placed ENEMY_VINE_SPROUT $62:$01.");
        static Vector2 Point(int packed) => new((packed & 15) * 16 + 8, (packed >> 4) * 16 + 8);

        void CheckLayout(OracleRoomData room, int seed)
        {
            // literal writes traced independently from @vine1/@vine2 and
            // @vines1/@vines2, including each edge and the unselected column.
            Dictionary<int, byte> writes = (room.Id, seed) switch
            {
                (0x61, 0x22) => new()
                {
                    [0x01] = 0x56, [0x02] = 0xd5, [0x03] = 0x4d,
                    [0x11] = 0x61, [0x12] = 0xd6, [0x13] = 0x5d, [0x22] = 0x8d
                },
                (0x61, 0x27) => new()
                {
                    [0x06] = 0x4d, [0x07] = 0xd5, [0x08] = 0x55,
                    [0x16] = 0x5d, [0x17] = 0xd6, [0x18] = 0x60, [0x27] = 0x8d
                },
                (0x51, 0x22) => new() { [0x71] = 0x46, [0x72] = 0xd4, [0x73] = 0x5c },
                (0x51, 0x27) => new() { [0x76] = 0x5b, [0x77] = 0xd4, [0x78] = 0x45 },
                (0x61, 0x32) => new() { [0x32] = 0x8c },
                _ => new()
            };
            for (int y = 0; y < 8; y++)
            for (int x = 0; x < 10; x++)
            {
                int packed = y * 16 + x;
                Vector2 point = Point(packed);
                byte expected = writes.GetValueOrDefault(packed, room.GetOriginalMetatile(point));
                FailIf(room.GetMetatile(point) != expected,
                    $"Room 0:{room.Id:x2}, sprout ${seed:x2}, tile ${packed:x2}: " +
                    $"expected ${expected:x2}, got ${room.GetMetatile(point):x2}.");
                if (expected is 0xd4 or 0xd5 or 0xd6)
                {
                    FailIf(room.GetTerrainInfo(point).Type != TerrainType.Vines,
                        $"Room 0:{room.Id:x2} tile ${packed:x2}/${expected:x2} is not climbable.");
                    using Image actualImage = room.BuildMimickedMetatileTexture(point).GetImage();
                    using Image expectedImage = room.BuildMimickedMetatileTexture(expected).GetImage();
                    FailIf(OracleGraphicsCache.PixelHash(actualImage) != OracleGraphicsCache.PixelHash(expectedImage),
                        $"Room 0:{room.Id:x2} tile ${packed:x2} did not render vine ${expected:x2}.");
                }
            }
            FailIf(_saveData.ReadWramByte(address) != seed,
                $"Room 0:{room.Id:x2} growth changed the saved sprout position ${seed:x2}.");
        }

        // fileManagement.initializeFile calls initializeVinePositions before
        // saving: all six defaults exist before any past sprout is parsed.
        byte[] defaults = [0x41, 0x22, 0x16, 0x35, 0x18, 0x53];
        OracleSaveData fresh = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        for (int subId = 0; subId < defaults.Length; subId++)
            FailIf(fresh.ReadWramByte(0xc8f0 + subId) != defaults[subId],
                $"New file wVinePositions+${subId:x2} must start at ${defaults[subId]:x2} before visiting the past.");

        // loading preserves the stored bytes. initializeVinePositions is a
        // new-file operation, including when a loaded entry happens to be zero.
        fresh.WriteWramByte(0xc8f0, 0);
        fresh.WriteWramByte(address, 0x27);
        fresh.WriteWramByte(0xc8f2, 0);
        byte[] stored = fresh.Serialize();
        FailIf(!OracleSaveData.TryDeserialize(stored, OracleGame.Ages, out OracleSaveData? restored) ||
            !restored!.Serialize().SequenceEqual(stored),
            "Loading vine positions must preserve the entire saved image.");

        var sprouts = new VineSproutDatabase();
        OracleRoomData rawRoom = _world.LoadRoom(1, 0x61);
        restored!.WriteWramByte(address, 0);
        rawRoom.SetPositionTileAndCollision(Point(0), 0x00, 0, 0);
        FailIf(sprouts.ResolvePosition(1, rawRoom, restored) != Point(0) || restored.ReadWramByte(address) != 0,
            "vineSprout_getPosition must use saved $00 when its tile is not a native respawnable tile.");
        rawRoom.SetPositionTileAndCollision(Point(0), 0xc0, 0, 0);
        FailIf(sprouts.ResolvePosition(1, rawRoom, restored) != Point(0x22) || restored.ReadWramByte(address) != 0,
            "vineSprout_getPosition must retain its native $c0 tile fallback without rewriting the save.");

        foreach (bool reloaded in new[] { false, true })
        foreach (bool batched in new[] { false, true })
        {
            OracleSaveData firstVisit = OracleSaveData.CreateStandardGame(OracleGame.Ages);
            if (reloaded)
            {
                FailIf(!OracleSaveData.TryDeserialize(firstVisit.Serialize(), OracleGame.Ages, out restored),
                    "Present-first save failed to reload.");
                firstVisit = restored!;
            }
            _saveData.RestoreFrom(firstVisit);
            for (int visit = 0; visit < 2; visit++)
            {
                LoadValidationRoom(0, 0x61);
                _player.WarpTo(Point(0x32));
                CheckLayout(_currentRoom, 0x22);
                StepGameplayUpdates(160, Vector2.Up, ["move_up"], batched: batched);
                FailIf(IsTransitioning || _activeGroup != 0 || _currentRoom.Id != 0x51 || _player.Position.Y >= 120,
                    $"Present-first vine climb failed on visit {visit + 1}, reloaded={reloaded}, batched={batched} " +
                    $"(room {_activeGroup:x1}:{_currentRoom.Id:x2}, Link {_player.Position}).");
                CheckLayout(_currentRoom, 0x22);
                FailIf(_saveData.HasRoomFlag(1, 0x61, OracleSaveData.RoomFlagVisited),
                    "Present-first vine regression unexpectedly visited room 1:61.");
            }
        }

        // reuse cached rooms across both branches, withered ground and a solid
        // mismatch ($01/$64): only collision-zero terrain receives tile $8c.
        foreach (byte seed in new byte[] { 0x22, 0x27, 0x32, 0x01, 0x22 })
        {
            _saveData.WriteWramByte(address, seed);
            foreach (int room in new[] { 0x61, 0x51 })
                CheckLayout(_rooms.GetRoom(0, room), seed);
        }

        foreach (byte target in new byte[] { 0x22, 0x27 })
        foreach (bool batched in new[] { false, true })
        {
            void Step(int updates)
            {
                StepGameplayUpdates(updates, Vector2.Zero, batched: batched);
            }
            void WalkUp(int updates)
            {
                StepGameplayUpdates(updates, Vector2.Up, ["move_up"], batched: batched);
            }

            byte start = (byte)(target + 0x10);
            _saveData.WriteWramByte(address, start);
            // Inspect the native parser's reservation before common HUD
            // graphics can reuse its scratch bytes.
            _runtimeState.SetField("wDontUpdateStatusBar", 1);
            LoadValidationRoom(1, 0x61);
            _runtimeState.SetField("wDontUpdateStatusBar", 0);
            // mainData.s declares $62:$01 at $00,$00. Op$07 reserves that
            // position before state zero restores wVinePositions+$01.
            var nativePlacement = new BraceletRom(_currentRoom,_player.Position,2,0xff);
            nativePlacement.LoadSave(_saveData);
            nativePlacement.ParseObjectStream([0xf7,0,0x62,1,0,0,0xff]);
            var vinePlacement = _entities.EntityAdapters<VineSproutRoomEntity>().Single();
            int vineIndex = _entities.EnemySlots.IndexOf(vinePlacement);
            var captured = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["enemy"][vineIndex];
            FailIf(!captured.fields.TryGetValue("enabled", out var enabled) ||
                Convert.ToInt32(enabled) != nativePlacement[0xd080],
                "Vine sprout must publish its actual parsed physical enabled byte.");
            FailIf(_entities.Entities<VineSproutRoomEntity>().Single().Position != Vector2.Zero ||
                _entities.RuntimeState.ReadWramByte(0xcec1) != nativePlacement[0xcec1] ||
                _entities.RuntimeState.ReadWramByte(0xced0) != nativePlacement[0xced0] ||
                nativePlacement[0xcec1] != 1 || nativePlacement[0xced0] != 0,
                "Vine sprout placement must reserve declared $00 before resolving its saved position.");
            // approach from real clear ground below the sprout, preserving all
            // source room geometry. No direct UpdatePushAttempt invocation.
            _player.WarpTo(Point(start + 0x10));
            Step(1);
            VineSproutRoomEntity sprout = _entities.Entities<VineSproutRoomEntity>().Single();
            FailIf(sprout.Position != Point(start) || sprout.PersistedPosition != start,
                $"Room 1:61 did not restore sprout $62:$01 at ${start:x2}.");
            WalkUp(10);
            FailIf(sprout.Moving || sprout.PushCounter == 20 || sprout.PersistedPosition != start,
                "Room 1:61 approach failed to begin an incomplete sprout push.");
            Step(1);
            FailIf(sprout.PushCounter != 20 || sprout.Moving,
                "Room 1:61 releasing direction did not cancel the incomplete push.");
            WalkUp(18);
            FailIf(sprout.Moving || sprout.PersistedPosition != start,
                "Room 1:61 sprout moved before the 20-update push completed.");
            WalkUp(2);
            FailIf(!sprout.Moving || sprout.PersistedPosition != start,
                "Room 1:61 completed push did not start movement with the old saved position.");
            int remaining = sprout.MoveCounter;
            Step(remaining - 1);
            FailIf(!sprout.Moving || sprout.PersistedPosition != start,
                "Room 1:61 sprout persisted before the last movement update.");
            Step(1);
            FailIf(sprout.Moving || sprout.Position != Point(target) || sprout.PersistedPosition != target,
                $"Room 1:61 sprout failed to settle and save position ${target:x2}.");
            Step(3);
            LoadValidationRoom(1, 0x61);
            _player.WarpTo(Point(start));
            Step(1);
            FailIf(_entities.Entities<VineSproutRoomEntity>().Single().Position != Point(target),
                $"Room 1:61 re-entry lost saved position ${target:x2}.");

            // exercise destination load and room scrolling in the actual
            // gameplay scheduler, including several updates per host frame.
            StageHarpWarpRequest(_transitions, _player, _player.Position);
            for (int updates = 0; IsTransitioning && updates < 1000; updates += 4) Step(4);
            FailIf(IsTransitioning || _activeGroup != 0 || _currentRoom.Id != 0x61,
                $"Sprout ${target:x2} time travel failed to reach room 0:61.");
            CheckLayout(_currentRoom, target);
            WalkUp(160);
            FailIf(IsTransitioning || _activeGroup != 0 || _currentRoom.Id != 0x51 || _player.Position.Y >= 120,
                $"Sprout ${target:x2} vine did not carry Link from 0:61 into 0:51 " +
                $"(room {_activeGroup:x1}:{_currentRoom.Id:x2}, Link {_player.Position}, batched={batched}).");
            CheckLayout(_currentRoom, target);
            LoadValidationRoom(0, 0x61);
            _player.WarpTo(Point(start));
            CheckLayout(_currentRoom, target);
            WalkUp(160);
            FailIf(IsTransitioning || _currentRoom.Id != 0x51,
                $"Sprout ${target:x2} vine failed a repeated climb after room re-entry.");
        }
        GD.Print("Validated Talus Peaks $62:$01 push cancellation/completion, saved positions $22/$27, " +
            "new-file defaults, exact loaded bytes, native respawnable-tile fallback, present-first 0:61/0:51 climbing, vine tiles and collision, " +
            "misaligned/solid branches, time travel, repeated climbing, and batched updates.");
    }
}

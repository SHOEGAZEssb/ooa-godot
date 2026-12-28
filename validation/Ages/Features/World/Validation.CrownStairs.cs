
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateCrownSwordEnemyFadeInitialization()
    {
        foreach (bool batch in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            _player.ApplicationUpdateOwned = true;
            for (int repeat = 0; repeat < 2; repeat++)
            {
                LoadValidationRoom(4, 0xa4);
                _entities.Clear();
                Vector2 stair = new(152, 72);
                FailIf(_currentRoom.GetMetatile(stair) != 0x44,
                    "4:$a4 stair $49 must retain source tile $44.");
                Vector2 approach = Vector2.Zero;
                foreach (Vector2 offset in new[] { Vector2.Down, Vector2.Right, Vector2.Left, Vector2.Up })
                {
                    if (_collision.Collides(stair + offset * 16) || _currentRoom.IsSolid(stair + offset * 8))
                        continue;
                    approach = -offset;
                    _player.WarpTo(stair + offset * 16);
                    break;
                }
                FailIf(approach == Vector2.Zero, "4:$a4 stair $49 needs a reachable adjacent floor approach.");
                for (int i = 0; !IsTransitioning && i < 40; i++)
                    StepHostGameplayUpdates(1, approach);
                FailIf(!IsTransitioning, "Walking onto 4:$a4/$49 must begin the stair warp.");
                StepHostGameplayUpdates(32, Vector2.Zero, batched: batch);
                FailIf(_rooms.ActiveGroup != 4 || _rooms.CurrentRoom.Id != 0xb7 ||
                    !_transitions.PaletteFadeActive || _warpFade.Color.A != 1,
                    "4:$b7 must load under opaque white before its first destination enemy pass.");

                // enemyData.s group4Mapb7: ENEMY $3d:$00 at Y=$68,X=$78.
                // swordEnemies.s state0 creates PART $1d, sets state8/visible,
                // counter1=$01 and subid-$00 chase cooldown=$14.
                var moblin = _entities.Entities<SwordEnemyCharacter>().Single();
                FailIf(moblin.State != SwordEnemyState.Uninitialized ||
                    _entities.EntityAdapters<EnemySwordRoomEntity>().Any(),
                    "4:$b7 placed ENEMY $3d must remain pending, without PART $1d, on CUTSCENE_03's reload update.");
                // ENEMY $3d uses the imported $91 header; PART $1d has
                // header zero. A cold moblin yields one native VBlank.
                byte moblinHeader = EnemyDefinitionDatabase.For(AgesGameContent.AssetRoot).GraphicsHeader(EnemyId.SwordMoblin);
                int headers = _runtimeState.FieldAddress("wLoadedObjectGfx");
                int transfers = Enumerable.Range(0,8).Any(slot => _runtimeState.ReadWramByte(headers + slot * 2) == moblinHeader) ? 0 : 1;
                long hostStart = Application.UpdateCount;
                StepGameplayUpdates(1, Vector2.Zero, batched: batch);
                FailIf(Application.UpdateCount - hostStart != 1 + transfers,
                    "The source moblin header must suspend only when cold.");
                FailIf(moblin.Record.Id != 0x3d || moblin.Record.SubId != 0 ||
                    moblin.Position != new Vector2(120, 104) || !moblin.Visible ||
                    moblin.State != SwordEnemyState.Wandering || moblin.Counter1 != 1 ||
                    moblin.Counter2 != 0x14 || moblin.Angle is not (0 or 8 or 16 or 24) ||
                    _entities.EntityAdapters<EnemySwordRoomEntity>().Count() != 1,
                    "4:$b7 ENEMY $3d:$00 must finish state0 and create PART $1d on the first arrival object pass.");
                int angle = moblin.Angle, animation = moblin.AnimationFrame;
                var random = CaptureOracleRandomForValidation();
                // cutscene03 restores the LCD and consumes palette visit 1
                // before the destination object pass. Each VBlank continues
                // the same mode-07 thread, including graphics continuations.
                FailIf(_transitions.NativeArrivalPaletteOffset != 30 - transfers,
                    $"4:$b7 first arrival pass palette offset {_transitions.NativeArrivalPaletteOffset}, expected {30-transfers}.");
                int paletteOffset = 30 - transfers;
                while (paletteOffset > 0)
                {
                    StepHostGameplayUpdates(1, Vector2.Zero, batched: batch);
                    paletteOffset--;
                    FailIf(_transitions.NativeArrivalPaletteOffset != paletteOffset || !moblin.Visible ||
                        moblin.Position != new Vector2(120, 104) ||
                        moblin.State != SwordEnemyState.Wandering || moblin.Counter1 != 1 ||
                        moblin.Counter2 != 0x14 || moblin.Angle != angle ||
                        moblin.AnimationFrame != animation ||
                        CaptureOracleRandomForValidation().Calls != random.Calls ||
                        _entities.EntityAdapters<EnemySwordRoomEntity>().Count() != 1,
                        $"4:$b7 must retain state and RNG through palette offset {paletteOffset}; actual {_transitions.NativeArrivalPaletteOffset}.");
                }
                // The independent palette handler stops on borrow after the
                // terminal main-thread pass; the following update admits AI.
                StepHostGameplayUpdates(1, Vector2.Zero, batched: batch);
                FailIf(IsTransitioning || !moblin.Visible || moblin.Counter2 != 0x14,
                    $"4:$b7 ENEMY $3d terminal palette borrow must retain frozen state, actual counter={moblin.Counter2}.");
                StepHostGameplayUpdates(1, Vector2.Zero, batched: batch);
                FailIf(!moblin.Visible || moblin.Counter2 != 0x13,
                    "4:$b7 ENEMY $3d must continue normally after fade completion.");
            }
        }
        ReinitializeGameplayForValidation();
    }

    [Godot.IgnoreMember]
    private void ValidateCrownStairEnemyFadeInitialization()
    {
        foreach (bool batch in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            _player.ApplicationUpdateOwned = true;
            for (int repeat = 0; repeat < 2; repeat++)
            {
                LoadValidationRoom(4, 0xae);
                _entities.Clear(); // isolate the approach; retain all destination objects.
                Vector2 stair = new(88, 88);
                FailIf(_currentRoom.GetMetatile(stair) != 0x45,
                    "4:$ae stair $55 must retain source tile $45 for the 4:$9f arrival.");
                Vector2 approach = Vector2.Zero;
                foreach (Vector2 offset in new[] { Vector2.Down, Vector2.Right, Vector2.Left, Vector2.Up })
                {
                    if (_collision.Collides(stair + offset * 16) || _currentRoom.IsSolid(stair + offset * 8))
                        continue;
                    approach = -offset;
                    _player.WarpTo(stair + offset * 16);
                    break;
                }
                FailIf(approach == Vector2.Zero, "4:$ae stair $55 needs a reachable adjacent floor approach.");
                for (int i = 0; !IsTransitioning && i < 40; i++)
                    StepHostGameplayUpdates(1, approach);
                FailIf(!IsTransitioning || _rooms.CurrentRoom.Id != 0xae,
                    "Walking onto 4:$ae stair $55 must begin the source fade.");
                // The fade thread's terminal visit returns to its caller;
                // cutscene03 polls that cleared mode on the next visit.
                StepHostGameplayUpdates(30, Vector2.Zero, batched: batch);
                FailIf(_rooms.CurrentRoom.Id != 0xae || !_transitions.PaletteFadeActive,
                    "4:$ae must retain its source room through the active fade.");
                StepHostGameplayUpdates(1, Vector2.Zero, batched: batch);
                FailIf(_rooms.CurrentRoom.Id != 0xae || _transitions.PhaseName != "LoadFadedRoom",
                    $"4:$ae terminal fade must select the deferred load: room={_rooms.CurrentRoom.Id:x2}, phase={_transitions.PhaseName}.");
                StepHostGameplayUpdates(1, Vector2.Zero, batched: batch);
                FailIf(_rooms.ActiveGroup != 4 || _rooms.CurrentRoom.Id != 0x9f ||
                    _player.Position != stair || !IsTransitioning || !_transitions.PaletteFadeActive,
                    "Stair arrival must load 4:$9f/$55 under the white fade.");

                // enemyData.s group4Map9f: two fixed ENEMY $19:$00 followed
                // by two random ENEMY $24:$00. bank0.updateEnemies dispatches
                // state/substate zero even with wPaletteThread_mode active.
                var whisps = _entities.Entities<WhispCharacter>();
                var likes = _entities.Entities<LikeLikeCharacter>();
                FailIf(whisps.Count != 2 || likes.Count != 2 ||
                    whisps[0].Position != new Vector2(120, 56) || whisps[1].Position != new Vector2(120, 136),
                    "4:$9f must load the source's two fixed Whisps and two random Like Likes.");
                // CUTSCENE_03 returns after initializeRoom. Destination
                // state0 first runs in the following cutscene00 object pass.
                FailIf(whisps.Any(w => w.Initialized) || likes.Any(l => l.State != 0),
                    "4:$9f enemy state0 must remain pending on the reload update.");
                StepHostGameplayUpdates(1, Vector2.Zero, batched: batch);
                int arrivalPaints = 1;
                byte playtime = _saveData.ReadField("wPlaytimeCounter");
                // Cold state-zero graphics suspend the same object pass but
                // the native palette thread still advances on those VBlanks.
                while (_gameplaySession!.ObjectPassSuspended)
                {
                    StepHostGameplayUpdates(1, Vector2.Zero);
                    arrivalPaints++;
                    FailIf(_saveData.ReadField("wPlaytimeCounter") != playtime || arrivalPaints > ObjectSlotPool.Capacity,
                        "Crown graphics continuation must not advance the logical clock.");
                }
                FailIf(whisps.Any(w => !w.Initialized || !w.Visible || w.Angle is not (4 or 12 or 20 or 28)) ||
                    likes.Any(l => l.State != 8 || !l.Visible),
                    "4:$9f ENEMY $19/$24 state0 must initialize and become visible before white fades away.");
                var positions = whisps.Select(w => w.Position).ToArray();
                var angles = whisps.Select(w => w.Angle).ToArray();
                var likePositions = likes.Select(l => l.Position).ToArray();
                var random = CaptureOracleRandomForValidation();
                // LCD restoration consumed the first palette visit before
                // the first main-thread object pass.
                int paletteOffset = 31 - arrivalPaints;
                FailIf(_transitions.NativeArrivalPaletteOffset != paletteOffset,
                    $"4:$9f initial palette offset {_transitions.NativeArrivalPaletteOffset}/{paletteOffset}.");
                while (paletteOffset > 0)
                {
                    StepHostGameplayUpdates(1, Vector2.Zero, batched: batch);
                    paletteOffset--;
                    var currentRandom = CaptureOracleRandomForValidation();
                    FailIf(_transitions.NativeArrivalPaletteOffset != paletteOffset || !IsTransitioning ||
                        whisps.Where((w, i) => !w.Visible || w.Position != positions[i] || w.Angle != angles[i]).Any() ||
                        likes.Where((l, i) => !l.Visible || l.State != 8 || l.Position != likePositions[i]).Any() ||
                        currentRandom.Calls != random.Calls || currentRandom.Rng1 != random.Rng1 ||
                        currentRandom.Rng2 != random.Rng2 || currentRandom.PlacementIndex != random.PlacementIndex ||
                        !currentRandom.PlacementBuffer.SequenceEqual(random.PlacementBuffer),
                        $"4:$9f initialized enemies must remain visible and frozen through palette offset {paletteOffset}.");
                }
                StepHostGameplayUpdates(1, Vector2.Zero, batched: batch);
                FailIf(IsTransitioning || _transitions.PaletteFadeActive ||
                    whisps.Where((w, i) => !w.Visible || w.Position != positions[i]).Any() ||
                    likes.Any(l => !l.Visible || l.State != 8),
                    "4:$9f terminal palette borrow must not advance enemies before the next main visit.");
                StepHostGameplayUpdates(1, Vector2.Zero, batched: batch);
                FailIf(whisps.Where((w, i) => !w.Visible || w.Position == positions[i]).Any() ||
                    likes.Any(l => !l.Visible || l.State != 10),
                    "4:$9f enemies must resume state8 after the terminal borrow.");
                var afterFade = whisps.Select(w => w.Position).ToArray();
                StepHostGameplayUpdates(1, Vector2.Zero, batched: batch);
                FailIf(whisps.Where((w, i) => !w.Visible || w.Position == afterFade[i]).Any(),
                    "4:$9f Whisps must continue moving after the fade completes.");
            }
        }
        ReinitializeGameplayForValidation();
        GD.Print("Validated 4:$ae stair arrival into 4:$9f: enemy visibility during white fade, frozen state/RNG, exact resume and repeat in single/batched updates.");
    }

    [Godot.IgnoreMember]
    private void ValidateCrownStairs()
    {
        _player.ApplicationUpdateOwned = true;
        // source room binaries, group4WarpSources/group6WarpDestTable and
        // dungeon5 floor cells. Explicit passages plus every floor fallback.
        foreach (var route in new (int Room, int Pos, int Tile, int Group, int Dest, int Arrival)[]
        {
            (Room:0x99, Pos:0x23, Tile:0x45, Group:6, Dest:0x98, Arrival:0x01),
            (0x9b,0x12,0x45,6,0x98,0x0d), (0x9c,0x87,0x44,6,0x96,0xad),
            (0xa0,0x22,0x45,6,0x97,0x01), (0xa2,0x87,0x45,6,0x94,0x0c),
            (0xa3,0x17,0x45,6,0x97,0x0d), (0xa4,0x64,0x45,6,0x93,0x02),
            (0xad,0x27,0x45,6,0x95,0x02),
            (0x9a,0x2c,0x44,4,0xa7,0x2c), (0x9c,0x27,0x44,4,0xaa,0x27),
            (0x9d,0x17,0x44,4,0xab,0x17), (0x9f,0x55,0x44,4,0xae,0x55),
            (0xa1,0x17,0x44,4,0xb1,0x17), (0xa4,0x49,0x44,4,0xb7,0x49),
            (0xa6,0x5a,0x44,4,0xbc,0x5a), (0xa7,0x2c,0x45,4,0x9a,0x2c),
            (0xaa,0x27,0x45,4,0x9c,0x27), (0xae,0x55,0x45,4,0x9f,0x55),
            (0xb1,0x17,0x45,4,0xa1,0x17), (0xb7,0x49,0x45,4,0xa4,0x49),
            (0xbc,0x5a,0x45,4,0xa6,0x5a)
        })
        for (int repeat = 0; repeat < 2; repeat++)
        {
            LoadValidationRoom(4, route.Room);
            _entities.Clear(); // isolate the static stair from combat and puzzle controllers.
            Vector2 center = new((route.Pos & 15) * 16 + 8, (route.Pos >> 4) * 16 + 8);
            FailIf(_currentRoom.GetMetatile(center) != route.Tile,
                $"Crown stair4:{route.Room:x2}/${route.Pos:x2} must retain its original tile${route.Tile:x2}.");
            Vector2 approach = Vector2.Zero;
            foreach (Vector2 offset in new[] { Vector2.Down, Vector2.Right, Vector2.Left, Vector2.Up })
            {
                Vector2 start = center + offset * 16;
                if (start.X < 8 || start.Y < 8 || start.X >= _currentRoom.Width - 8 || start.Y >= _currentRoom.Height - 8 ||
                    _collision.Collides(start) || _currentRoom.IsSolid(center + offset * 8)) continue;
                approach = -offset;
                _player.WarpTo(start);
                break;
            }
            FailIf(approach == Vector2.Zero, $"No adjacent floor approach to Crown stair4:{route.Room:x2}/${route.Pos:x2}.");
            for (int i = 0; !_transitions.IsTransitioning && i < 40; i++)
                StepHostGameplayUpdates(1, approach);
            FailIf(!_transitions.IsTransitioning,
                $"Movement must reach Crown stair4:{route.Room:x2}/${route.Pos:x2} from its actual adjacent floor.");
            for (int i = 0; _rooms.ActiveGroup == 4 && _rooms.CurrentRoom.Id == route.Room && i < 160; i++)
                StepHostGameplayUpdates(1, Vector2.Zero);
            Vector2 arrival = new((route.Arrival & 15) * 16 + 8, (route.Arrival >> 4) * 16 + 8);
            FailIf(_rooms.ActiveGroup != route.Group || _rooms.CurrentRoom.Id != route.Dest || _player.Position != arrival,
                $"Crown stair4:{route.Room:x2}/${route.Pos:x2} expected{route.Group:x1}:{route.Dest:x2}/${route.Arrival:x2}, " +
                $"got{_rooms.ActiveGroup:x1}:{_rooms.CurrentRoom.Id:x2} at{_player.Position}.");
            for (int i = 0; _transitions.IsTransitioning && i < 160; i++) StepHostGameplayUpdates(1, Vector2.Zero);
            FailIf(_transitions.IsTransitioning, "Crown stair arrival must release the transition.");
            LoadValidationRoom(0, 0x60);
        }
    }
}

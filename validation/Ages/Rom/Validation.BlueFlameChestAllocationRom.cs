
namespace Oracles;

public sealed partial class ValidationRoot
{
    private void CompareBlueFlameChestAllocationRom()
    {
        foreach (bool collected in new[] { true, false })
        foreach (int free in new[] { 3, 0, 1, 2, 4, 5, 6, 7 })
        {
            ReinitializeGameplayForValidation();
            _saveData.SetRoomFlag(4,0x90,OracleSaveData.RoomFlagItem,collected);
            LoadValidationRoom(4,0x90); _entities.Clear();
            // actual scroll activation clears shared room variables before
            // parsing. The isolated manager call below does not own that clear.
            _rooms.SetLoadedRoom(4,_currentRoom);
            var seed = _random.CaptureState();
            var rom = new SomariaRom(_saveData,seed,_currentRoom,0,200,136);
            rom.InitializeLinkGameplay(); rom.InitializeLinkWalkingAnimation();
            // declare frozen outgoing ENEMY capacity; exclude enemy producers.
            foreach (int slot in Enumerable.Range(0,16)) _entities.EnemySlots.Reserve(slot);
            for (int slot = 0; slot < 16; slot++)
            {
                int address = (0xd0+slot)*256+0x80;
                rom[address] = 2; rom[address+1] = 8; rom[address+4] = 8;
            }
            for (int slot = 2; slot < 16-free; slot++)
            {
                _entities.Spawn<StationaryDebrisEffect>(new PuzzlePuffSpawn(new(224,144),SoundId.MusNone,AlwaysUpdates:false));
                int address = (0xd0+slot)*256+0x40;
                rom[address] = 2; rom[address+1] = 5; rom[address+4] = 1; rom[address+6] = 60;
                rom[address+0xb] = 144; rom[address+0xd] = 224;
            }
            var frontend = SomariaPrivate<FrontendRom>(rom,"_rom");
            rom[0xcc05] = 0xff; rom[0xcd00] = 4; frontend.ApplyRoomTileSubstitutions();
            rom[0xcd00] = 8; frontend.Call(0x55b7,0x12);
            _entities.BeginScreenTransition(4,_currentRoom,Vector2.Zero,_player);
            _entities.AdvanceEntityFrames(FixedUpdateClock.UpdateDelta, _player);
            rom.AdvanceInteractions(_entities.FrameCounter);
            int[] native = Enumerable.Range(0xd2,14).Select(page => page*256+0x40)
                .Where(address => rom[address] != 0 && rom[address+1] != 5).ToArray();
            var actors = SomariaPrivate<List<IRoomEntity>>(_entities,"_activeEntities")
                .Where(entity => entity is ColoredCubeRoomEntity or ColoredCubeSensorRoomEntity or DungeonPuzzleChestRoomEntity or ColoredCubeFlameRoomEntity)
                .OrderBy(entity => _entities.InteractionSlot(entity.Node)).ToArray();
            int expectedCount = free-(collected && free >= 3 ? 1 : 0);
            FailIf(actors.Length != native.Length || actors.Length != expectedCount,
                $"Original cube/chest/flame parser$4:$90, item={collected}, free={free}: actor count={actors.Length}/{native.Length}, expected={expectedCount}.");
            // original mainData.s order: cube, sensor, chest, then four flames.
            (int Id,int Sub,int X,int Y)[] rows = [(0x19,0,0x68,0x38),(0x21,3,0x48,0x78),(0x21,0x12,0x48,0x88),
                (0x1a,0,0x38,0x5e),(0x1a,0,0x58,0x5e),(0x1a,0,0x38,0x7e),(0x1a,0,0x58,0x7e)];
            var captured = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"];
            for (int index = 0; index < actors.Length; index++)
            {
                int address = native[index], original = (address>>8)-0xd0-(16-free);
                var row = rows[original];
                FailIf(_entities.InteractionSlot(actors[index].Node) != (address>>8)-0xd0 ||
                    rom[address+1] != row.Id || rom[address+2] != row.Sub || rom[address+0xd] != row.X || rom[address+0xb] != row.Y,
                    "Collected chest must allocate in source order before its first-pass deletion; subsequent flames retain their original physical slots.");
                if (actors[index] is ColoredCubeFlameRoomEntity)
                {
                    var sample = captured[(address >> 8) & 15];
                    foreach (var (field, offset) in new (string, int)[] { ("enabled", 0), ("id", 1), ("subid", 2),
                        ("state", 4), ("visible_flags", 0x1a), ("anim_counter", 0x20), ("anim_parameter", 0x21) })
                        FailIf(Convert.ToInt32(sample.fields[field]) != rom[address + offset],
                            $"Cube flame parser item={collected}, free={free}, slot={address:x4}: {field} differs.");
                    FailIf(Convert.ToInt32(sample.fields["x_fixed"]) != rom.Word(address + 0x0c) ||
                        Convert.ToInt32(sample.fields["y_fixed"]) != rom.Word(address + 0x0a) ||
                        sample.fields["visible"] is not bool visible || visible != ((rom[address + 0x1a] & 0x80) != 0),
                        "Cube flame parser must preserve position and visibility.");
                }
            }
            FailIf(_runtimeState.ReadWramByte(AgesWramAddress.wRotatingCubeColor) != rom[0xccad] ||
                _runtimeState.ReadWramByte(AgesWramAddress.wRotatingCubePos) != rom[0xccae],
                $"Cube allocation item={collected}, free={free}: shared color/position=${_runtimeState.ReadWramByte(AgesWramAddress.wRotatingCubeColor):x2}/${_runtimeState.ReadWramByte(AgesWramAddress.wRotatingCubePos):x2}, native=${rom[0xccad]:x2}/${rom[0xccae]:x2}.");
            FailIf(RandomDiffers(seed, rom[0xff94], rom[0xff95], rom.RandomCalls) || rom.Sounds.Any(),
                "Cube/chest/flame allocation and pending scroll updates must preserve native parser RNG/cues.");
            _entities.FinishScreenTransition();
            FailIf(_entities.Entities<ColoredCubeFlameRoomEntity>().Count != (free > 3 ? free-3 : 0),
                "Deleting a collected chest must not retry flame rows skipped earlier by the parser.");
        }
        CompareColoredCubeFlameRegistersRom();
        CompareColoredCubeSensorRegistersRom();
        CompareColoredCubeTriggerAdmissionRom();
    }

    private void CompareColoredCubeTriggerAdmissionRom()
    {
        ReinitializeGameplayForValidation(); LoadValidationRoom(4, 0x20);
        var trigger = _entities.Entities<ColoredCubeSensorRoomEntity>().Single(actor => !actor.IsLightSensor);
        int index = _entities.InteractionSlot(trigger);
        int address = 0xd040 + index * 256;
        var native = new BraceletRom(_currentRoom, _player.PrecisePosition, ObjectDirection.Up, 0xff, game: OracleGame.Ages);
        native.LoadSave(_saveData);
        native[0xcc05] = 2;
        native.GeneratePlacementBuffer();
        native.ParseObjectAddress(0x674c); // group4Map20ObjectData
        var actual = TasObjectSlots.CaptureSlot(_gameplaySession!, _player, true, "interaction", index);
        foreach (var (field, offset) in new (string, int)[] { ("enabled",0), ("id",1), ("subid",2), ("state",4) })
            FailIf(!actual.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[address + offset],
                $"The actual placed blue-cube trigger $21:$19 {field} differs.");

    }

    private void CompareColoredCubeSensorRegistersRom()
    {
        foreach (bool restrictedFirst in new[] { false, true })
        foreach (bool startsOnSensor in new[] { false, true })
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(4, 0x90);
            _entities.Clear();
            var declared = new DeclaredColoredCubeState(_runtimeState);
            _entities.AddEntity(declared);
            var puzzle = declared.ColoredCubePuzzleState;
            var record = new SkullDungeonDatabase().GetRoomRecords(4, 0x90)
                .Single(row => row.Kind == DungeonObjectKind.CubeLightSensor);
            var cues = new List<int>();
            var sensor = new ColoredCubeSensorRoomEntity(record, _currentRoom, puzzle, (_, _) => { }, cues.Add);
            _entities.AddEntity(sensor);
            int at = 0xd040 + _entities.InteractionSlot(sensor) * 256;
            int tile = _currentRoom.GetPackedPosition(record.Position);
            var seed = _random.CaptureState();
            var rom = new SomariaRom(_saveData, seed, _currentRoom, 0, 200, 136);
            rom.InitializeLinkGameplay();
            _runtimeState.SetWramByte(AgesWramAddress.wScrollMode, 1);
            _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects, 0);
            _runtimeState.SetWramByte(AgesWramAddress.wTextIsActive, 0);
            rom[0xcd00] = 1; rom[0xcc8a] = 0; rom[0xcba0] = 0;
            rom[at] = 1; rom[at + 1] = (byte)record.Id; rom[at + 2] = (byte)record.SubId;
            rom[at + 0x0b] = (byte)record.Y; rom[at + 0x0d] = (byte)record.X;
            int visit = 0;
            foreach (int position in new[] { startsOnSensor ? tile : 0x36, tile, tile, 0x36, tile, 0x37, tile })
            {
                puzzle.CubePosition = position; puzzle.CubeColor = 2;
                rom[0xccae] = (byte)position; rom[0xccad] = 2;
                // Scroll/state-zero admission must initialize immediately,
                // then freeze the latch until ordinary dispatch resumes.
                bool restricted = restrictedFirst && visit < 3;
                _runtimeState.SetWramByte(AgesWramAddress.wScrollMode, (byte)(restricted ? 8 : 1));
                rom[0xcd00] = restricted ? (byte)8 : (byte)1;
                rom.AdvanceInteractions(visit);
                if (restricted) _entities.DispatchScrollingObjects(_player);
                else _entities.UpdateNativeInteractionPass(_player, visit, lcdDisabled: true);
                visit++;
                var slot = TasObjectSlots.CaptureSlot(_gameplaySession!, _player, true, "interaction", (at >> 8) & 15);
                foreach (var (field, offset) in new (string, int)[] { ("enabled", 0), ("id", 1), ("subid", 2),
                    ("state", 4), ("var03", 3) })
                    FailIf(!slot.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != rom[at + offset],
                        $"Cube sensor visit {visit}: {field} {value}/{rom[at + offset]}.");
                FailIf(Convert.ToInt32(slot.fields["x_fixed"]) != rom.Word(at + 12) ||
                    Convert.ToInt32(slot.fields["y_fixed"]) != rom.Word(at + 10) ||
                    puzzle.CubeColor != rom[0xccad] || !cues.SequenceEqual(rom.Sounds),
                    "Cube sensor must light only on the actual native tile arrival and preserve the last-position latch.");
            }
        }
    }

    private void CompareColoredCubeFlameRegistersRom()
    {
        ReinitializeGameplayForValidation(); LoadValidationRoom(4, 0x90);
        _entities.Clear();
        var declared = new DeclaredColoredCubeState(_runtimeState);
        _entities.AddEntity(declared);
        var puzzle = declared.ColoredCubePuzzleState;
        puzzle.CubePosition = 0; puzzle.CubeColor = 0;
        var seed = _random.CaptureState();
        var rom = new SomariaRom(_saveData, seed, _currentRoom, 0, 200, 136);
        rom.InitializeLinkGameplay();
        _runtimeState.SetWramByte(AgesWramAddress.wScrollMode, 1);
        _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects, 0);
        _runtimeState.SetWramByte(AgesWramAddress.wTextIsActive, 0);
        rom[0xcd00] = 1; rom[0xcc8a] = 0; rom[0xcba0] = 0;
        var visual = new AgesRoomEntityResources(_rooms).DungeonVisuals.Visual("cube-flame");
        var records = new SkullDungeonDatabase().GetRoomRecords(4, 0x90)
            .Where(row => row.Kind == DungeonObjectKind.CubeFlame).ToArray();
        FailIf(records.Length != 4, "Expected four original cube flame placements.");
        var slots = new List<int>();
        foreach (var record in records)
        {
            var flame = new ColoredCubeFlameRoomEntity(record, visual, puzzle, _runtimeState);
            _entities.AddEntity(flame);
            int address = 0xd040 + _entities.InteractionSlot(flame) * 256;
            slots.Add(address);
            rom[address] = 1; rom[address + 1] = (byte)record.Id; rom[address + 2] = (byte)record.SubId;
            rom[address + 0x0b] = (byte)record.Y; rom[address + 0x0d] = (byte)record.X;
        }
        void Compare()
        {
            var sampled = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"];
            foreach (int address in slots)
            {
                var slot = sampled[(address >> 8) & 15];
                foreach (var (field, offset) in new (string, int)[] { ("enabled", 0), ("id", 1), ("subid", 2),
                    ("state", 4), ("visible_flags", 0x1a), ("anim_counter", 0x20), ("anim_parameter", 0x21) })
                    FailIf(!slot.fields.TryGetValue(field, out var value) || value is not int observed || observed != rom[address + offset],
                        $"Cube flame color={puzzle.CubeColor:x2}, position={puzzle.CubePosition:x2}, slot={address:x4}: {field}={value}/{rom[address + offset]}.");
                FailIf(Convert.ToInt32(slot.fields["x_fixed"]) != rom.Word(address + 0x0c) ||
                    Convert.ToInt32(slot.fields["y_fixed"]) != rom.Word(address + 0x0a) ||
                    slot.fields["visible"] is not bool visible || visible != ((rom[address + 0x1a] & 0x80) != 0),
                    "Cube flame position/visibility differs from the original.");
                if ((rom[address + 0x1a] & 0x80) != 0)
                    FailIf(!slot.fields.TryGetValue("oam_flags", out var flags) || flags is not int palette ||
                        palette != rom[address + 0x1c], "Cube flame actual palette differs from the original.");
            }
        }
        Compare();
        // Wait for the declared cube producer, initialize unlit, then exercise
        // all palettes, uninterrupted animation, invisibility and resumed animation.
        int visit = 0;
        foreach (var (position, color, count) in new (byte, byte, int)[] {
            (0, 0, 3), (0x36, 0, 3), (0x36, 0x80, 9), (0x36, 0x81, 9),
            (0x36, 1, 11), (0x36, 0x82, 16), (0x36, 0x80, 16) })
        {
            puzzle.CubePosition = position; puzzle.CubeColor = color;
            rom[0xccae] = position; rom[0xccad] = color;
            for (int i = 0; i < count; i++, visit++)
            {
                rom.AdvanceInteractions(visit);
                _entities.UpdateNativeInteractionPass(_player, visit, lcdDisabled: true);
                Compare();
            }
        }
        FailIf(RandomDiffers(seed, rom[0xff94], rom[0xff95], rom.RandomCalls) || rom.Sounds.Any(),
            "Cube flame palette and animation changes must preserve RNG and audio cues.");
    }
}

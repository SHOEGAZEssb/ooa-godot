using System.Reflection;

namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateColoredCubeGraphicsRom()
    {
        WithGameplayCheckpoint(OracleGame.Ages, (root, _) =>
        {
            var session = root._gameplaySession!;
            var rooms = session.Rooms;
            var world = session.Entities;
            var player = root._scene.Player;
            const int group = 4, room = 0x20, cursor = 0xcc06, headers = cursor + 2;
            var destination = rooms.GetRoom(group, room);
            foreach (bool warm in new[] { false, true })
            {
                world.Clear();
                world.BeginScreenTransition(group, destination, Vector2.Right * destination.Width, player);
                rooms.RuntimeState.SetField("wScrollMode", 8);
                var native = new BraceletRom(destination, player.PrecisePosition, ObjectDirection.Right,
                    session.Inventory.ActiveRing, game: OracleGame.Ages);
                native.LoadSave(rooms.SaveData);
                native.SetNativeByte(0xcc2d, group);
                native.SetNativeByte(0xcc30, room);
                native[0xcd00] = 8;
                native.ParseObjectAddress(NativeObjectStreamDatabase.For(rooms.AssetRoot).Root(group, room));
                for (int address = cursor; address < headers + 16; address++)
                {
                    byte value = warm && address == headers + 12 ? (byte)0x77 :
                        warm && address == headers + 14 ? (byte)0x76 : (byte)0;
                    native.SetNativeByte(address, value);
                    rooms.RuntimeState.SetWramByte(address, value);
                }
                native.AdvanceInteractions(world.FrameCounter);
                var transfers = new List<byte>();
                int previousUpdate = world.FrameCounter;
                using (var pass = world.RunObjectPass(FixedUpdateClock.UpdateDelta, player))
                    while (pass.MoveNext()) transfers.Add(pass.Current);
                for (int address = cursor; address < headers + 16; address++)
                    FailIf(native.ReadNativeByte(address) != rooms.RuntimeState.ReadWramByte(address),
                        $"Cube graphics {(warm ? "warm" : "cold")} residency at ${address:x4}: native ${native.ReadNativeByte(address):x2}, clone ${rooms.RuntimeState.ReadWramByte(address):x2}.");
                FailIf(!transfers.SequenceEqual(warm ? Array.Empty<byte>() : new byte[] { 0x77, 0x76 }) ||
                    world.FrameCounter != previousUpdate,
                    $"Cube and flame state-zero graphics must resume the same object pass, transfers {string.Join(",", transfers)}.");
                world.FinishScreenTransition();
            }
        });
    }

    [Godot.IgnoreMember]
    private void ValidateColoredCubeEndpointCollisionRom()
    {
        LoadValidationRoom(4, 0x43);
        var cube = _entities.Entities<ColoredCubeRoomEntity>().Single();
        var initial = cube.Position;
        var endpoint = initial + Vector2.Right * 16;
        var start = initial + new Vector2(-9.61328125f, 2.8984375f);
        _player.WarpTo(start);
        _player.Face(Vector2I.Right);
        var native = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom,
            1, (int)start.X, (int)start.Y);
        native.InitializeLinkGameplay();
        int slot = 0xd040 + _entities.InteractionSlot(cube) * 256;
        native[slot] = 1; native[slot+1] = 0x19; native[slot+2] = (byte)cube.Orientation;
        native[slot+11] = (byte)initial.Y; native[slot+13] = (byte)initial.X;
        var spawns = new List<RoomEntitySpawn>();

        void Pose(Vector2 position)
        {
            _player.SetScriptedPosition(position);
            native.Word(0xd00c, (int)(position.X*256));
            native.Word(0xd00a, (int)(position.Y*256));
        }
        void Visit(int angle, int held)
        {
            _runtimeState.SetField("wLinkAngle", (byte)angle);
            _runtimeState.SetField("wGameKeysPressed", (byte)held);
            _runtimeState.SetField("wGameKeysJustPressed", 0);
            _runtimeState.SetField("wLinkGrabState", 0);
            native[_runtimeState.FieldAddress("wLinkAngle")] = (byte)angle;
            native[_runtimeState.FieldAddress("wGameKeysPressed")] = (byte)held;
            native[0xd008] = 1;
            native.AdvanceInteractions();
            cube.UpdateFrame(new(_player, _entities.FrameCounter, false, null), spawns);
            FailIf(cube.CollisionRadius != native[slot + 0x26] || cube.CollisionRadius != native[slot + 0x27],
                "Cube endpoint must use the initialized ROM collision radius in both axes.");
            var captured = TasObjectSlots.Capture(_gameplaySession!,_player,true).Slots["interaction"][_entities.InteractionSlot(cube)];
            foreach (var (field,offset) in new (string,int)[] { ("enabled",0),("id",1),("subid",2),("state",4),
                ("direction",8),("counter1",6),("counter2",7),("anim_counter",0x20) })
                FailIf(!captured.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != native[slot+offset],
                    $"Cube endpoint native field {field}={value}/{native[slot+offset]}.");
            FailIf(_player.PrecisePosition != new Vector2(native.Word(0xd00c),native.Word(0xd00a))/256 ||
                cube.Position != new Vector2(native[slot+13],native[slot+11]) || cube.Moving != (native[slot+4] == 2),
                $"Cube endpoint native visit differs: Link {_player.PrecisePosition*256}/{native.Word(0xd00c)},{native.Word(0xd00a)}, cube {cube.Position}/{native[slot+13]},{native[slot+11]}, moving {cube.Moving}/{native[slot+4]}.");
        }

        Pose(start);
        Visit(0xff, 0);
        FailIf(_player.PrecisePosition.X != initial.X - 12 + 99/256f,
            "Cube initialization must clamp Link once, preserving subpixels.");

        Pose(initial + new Vector2(-14, 2.8984375f));
        for (int i = 0; i < 20; i++) Visit(8, 0x10);
        FailIf(!cube.Moving, "Fixture must initiate the actual native rightward roll.");
        var overlap = endpoint + new Vector2(-9.61328125f, 2.8984375f);
        Pose(overlap);
        int movingVisits = 0;
        for (int i = 0; i < 32 && cube.Moving; i++)
        {
            Visit(8, 0x10);
            if (cube.Moving)
            {
                movingVisits++;
                FailIf(_player.PrecisePosition != overlap, "Intermediate cube roll must not clamp Link.");
            }
        }
        FailIf(movingVisits == 0 || cube.Moving || cube.Position != endpoint ||
            _player.PrecisePosition != endpoint + new Vector2(-12+99/256f,2.8984375f),
            "Cube completion must clamp Link at native endpoint with its fractional coordinates unchanged.");
    }

    [Godot.IgnoreMember]
    private void ValidateColoredCubePushAdmissionRom()
    {
        LoadValidationRoom(4, 0x20);
        var cube = _entities.Entities<ColoredCubeRoomEntity>().Single();
        Vector2 start = cube.Position + Vector2.Down * 14;
        _player.WarpTo(start);
        _player.Face(Vector2I.Up);
        var rom = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom,
            0, (int)start.X, (int)start.Y);
        rom.InitializeLinkGameplay();
        int slot = 0xd040 + _entities.InteractionSlot(cube) * 256;
        rom[slot] = 1;
        rom[slot + 1] = 0x19;
        rom[slot + 2] = (byte)cube.Orientation;
        rom[slot + 11] = (byte)cube.Position.Y;
        rom[slot + 13] = (byte)cube.Position.X;
        var spawns = new List<RoomEntitySpawn>();

        void Visit(int angle, int held, int pressed, int grab, int z, string context)
        {
            _runtimeState.SetField("wLinkAngle", (byte)angle);
            _runtimeState.SetField("wGameKeysPressed", (byte)held);
            _runtimeState.SetField("wGameKeysJustPressed", (byte)pressed);
            _runtimeState.SetField("wLinkGrabState", (byte)grab);
            _player.SetScriptedZHigh(unchecked((byte)z));
            foreach (var (symbol, value) in new[]
            {
                ("wLinkAngle", angle), ("wGameKeysPressed", held),
                ("wGameKeysJustPressed", pressed), ("wLinkGrabState", grab)
            })
                rom[_runtimeState.FieldAddress(symbol)] = (byte)value;
            rom[0xd00f] = unchecked((byte)z);
            rom[0xd008] = 0; // facing up, as the source checks separately from angle.
            rom.AdvanceInteractions();
            cube.UpdateFrame(new(_player, _entities.FrameCounter, false, null), spawns);
            FailIf(SomariaPrivate<int>(cube, "_pushCounter") != rom[slot + 6],
                $"Colored cube {context}: native push counter {rom[slot + 6]}, clone {SomariaPrivate<int>(cube, "_pushCounter")}.");
        }
        Visit(0xff, 0, 0, 0, 0, "native initialization");
        foreach (var (angle, held, pressed, grab, z, accepted, context) in new[]
        {
            (4, 0x50, 0, 0, 0, true, "diagonal up-right"),
            (0, 0x41, 0, 0, 0, false, "held A without fresh press"),
            (0, 0x41, 1, 0, 0, false, "fresh A"),
            (0, 0x40, 0, 2, 0, false, "grab state"),
            (0, 0x40, 0, 0, -1, false, "airborne"),
            (0xff, 0, 0, 0, 0, false, "neutral")
        })
        {
            Visit(0xff, 0, 0, 0, 0, "reset");
            Visit(angle, held, pressed, grab, z, context);
            FailIf(rom[slot + 6] != (accepted ? 19 : 20),
                $"Colored cube {context}: source push admission did not match expected probe.");
        }
    }

    [Godot.IgnoreMember]
    private void ValidateMermaidCubeRom()
    {
        const BindingFlags flags = BindingFlags.Instance|BindingFlags.NonPublic;
        foreach (bool batch in new[] { false,true })
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(5,0x21);
            _inventory.EquipA(0); _inventory.EquipB(0);
            _player.WarpTo(new(0x78,0x70)); _player.Face(Vector2I.Up);
            FailIf(_collision.Collides(_player.Position),"Mermaid cube approach must start below the original cube on reachable room$5:$21 floor.");
            var cube = _entities.Entities<ColoredCubeRoomEntity>().Single();
            var blue = _entities.Entities<ColoredCubeFloorSensorRoomEntity>().Single(sensor => sensor.Position == new Vector2(0x78,0x38));
            var active = SomariaPrivate<List<IRoomEntity>>(_entities,"_activeEntities");
            var free = typeof(RoomEntityManager).GetMethod("FreeEntity",flags)!;
            foreach (var entity in active.Where(entity => entity is not (ColoredCubeRoomEntity or ColoredCubeFloorSensorRoomEntity or DungeonPuzzleChestRoomEntity)).ToArray())
            { active.Remove(entity); free.Invoke(_entities,[entity]); }
            var seed = _random.CaptureState();
            var rom = new SomariaRom(_saveData,seed,_currentRoom,0,0x78,0x70);
            rom.InitializeLinkGameplay(); rom[0xd009] = 0xff;
            foreach (var entity in active)
            {
                int a = 0xd040+_entities.InteractionSlot(entity.Node)*256;
                rom[a] = 1; rom[a+1] = (byte)(entity == cube ? 0x19 : 0x90);
                rom[a+2] = (byte)(entity == cube ? 3 : entity == blue || entity is ColoredCubeFloorSensorRoomEntity ? 2 : 3);
                rom[a+11] = (byte)entity.Node.Position.Y; rom[a+13] = (byte)entity.Node.Position.X;
            }
            int p = 0xd040+_entities.InteractionSlot(cube)*256;
            var sounds = _sound.AttachPlayRequestAudit(); int update = 0;
            _runtimeState.SetWramByte(AgesWramAddress.wRotatingCubePos,rom[0xccae] = 0x99);
            _runtimeState.SetWramByte(AgesWramAddress.wRotatingCubeColor,rom[0xccad] = 0x81);
            void Step(int count = 1,Vector2 movement = default) => StepGameplayUpdates(count,movement,batched:batch,afterUpdate:() =>
            {
                int angle = movement == Vector2.Up ? 0 : movement == Vector2.Left ? 24 : movement == Vector2.Right ? 8 : 0xff;
                int held = movement == Vector2.Up ? 0x40 : movement == Vector2.Left ? 0x20 : movement == Vector2.Right ? 0x10 : 0;
                rom.UpdateGameplay(0,held,angle,_entities.FrameCounter); update++;
                int pushCounter = SomariaPrivate<int>(cube,"_pushCounter");
                FailIf(cube.Finished != (rom[p] == 0), $"Mermaid cube update{update}: native hazard deletion differs.");
                FailIf(!cube.Finished && (cube.Moving != (rom[p+4] == 2) || cube.Orientation != rom[p+8] ||
                    cube.Position != new Vector2(rom[p+13],rom[p+11]) || cube.Visible != ((rom[p+26]&128) != 0)),
                    $"Mermaid cube update{update}: native initialization/roll differs, runtime={cube.Moving}/{cube.Orientation}/{cube.Position}/{cube.Visible}, ROM={rom[p+4]}/{rom[p+8]}/{rom[p+13]},{rom[p+11]}/${rom[p+26]:x2}, push={pushCounter}/${rom[p+6]:x2}, Link={_player.PrecisePosition}/{rom.Word(0xd00c)/256f},{rom.Word(0xd00a)/256f}.");
                FailIf(_runtimeState.ReadWramByte(AgesWramAddress.wRotatingCubePos) != rom[0xccae] ||
                    _runtimeState.ReadWramByte(AgesWramAddress.wRotatingCubeColor) != rom[0xccad],
                    $"Mermaid cube update{update}: shared position/color writers differ, runtime=${_runtimeState.ReadWramByte(AgesWramAddress.wRotatingCubePos):x2}/${_runtimeState.ReadWramByte(AgesWramAddress.wRotatingCubeColor):x2}, ROM=${rom[0xccae]:x2}/${rom[0xccad]:x2}.");
                CompareSomariaMotionRom(rom,$"Mermaid cube update{update}");
                foreach (int packed in new[] { 0x57,0x47,0x37,0x36 })
                {
                    Vector2 point = new((packed&15)*16+8,(packed>>4)*16+8);
                    FailIf(_currentRoom.GetMetatile(point) != rom[0xcf00+packed] ||
                        _currentRoom.GetTerrainInfo(point).Collision != rom[0xce00+packed],
                        $"Mermaid cube update{update}: rolling cell${packed:x2} tile/solidity differs.");
                }
                FailIf(!sounds.Requests.SequenceEqual(rom.Sounds),$"Mermaid cube update{update}: native roll/pad sound order differs.");
                FailIf(RandomDiffers(seed, rom[0xff94], rom[0xff95], rom.RandomCalls),
                    $"Mermaid cube update{update}: global RNG differs.");
            });
            _dialogue.ShowGameplayMessage("Pending cube initialization",120); rom[0xcba0] = 1;
            Step(3); _dialogue.Close(); rom[0xcba0] = 0;
            FailIf(rom[0xccae] != 0x57 || rom[0xccad] != 2,"Native cube state0 must publish initial position$57/color$02 under text before the floor sensors.");
            bool paused = false;
            for (int i = 0; i < 160 && (cube.Position != new Vector2(0x78,0x38) || cube.Moving); i++)
            {
                Step(1,Vector2.Up);
                if (!paused && cube.Moving)
                {
                    paused = true;
                    _dialogue.ShowGameplayMessage("Pending cube roll",120); rom[0xcba0] = 1;
                    Step(3); _dialogue.Close(); rom[0xcba0] = 0;
                }
            }
            FailIf(cube.Position != new Vector2(0x78,0x38) || cube.Moving || !blue.Finished || rom[0xcf37] != 0xa0 || rom[0xce37] != 0x0f,
                "Two actual rolls through original geometry must match the blue pad and preserve the occupying cube's solidity.");
            // approach from the right around the original collision cell.
            Step(24,Vector2.Right); Step(12,Vector2.Up);
            for (int i = 0; i < 90 && (cube.Position != new Vector2(0x68,0x38) || cube.Moving); i++) Step(1,Vector2.Left);
            FailIf(cube.Position != new Vector2(0x68,0x38) || cube.Moving || rom[0xcf37] != 0xa0 || rom[0xce37] != 0 ||
                !blue.Finished || _entities.Entities<DungeonPuzzleChestRoomEntity>().Count != 1,
                "The cube's next roll must clear its old pad collision, retain completed floor and leave the other two pads/chest unresolved.");
            Step(4);
            Step(100,Vector2.Left);
            FailIf(cube.Finished || cube.Moving || cube.Position != new Vector2(0x58,0x38) || rom[0xccae] != 0x35 ||
                rom[0xcf34] != 0xf7 || rom[0xce34] == 0 || rom[0xce35] != 0x0f,
                "The cube must stop at$35: adjacent-tile solidity includes the original pit$34's hazard collision bits.");
        }
        GD.Print("Validated clean-US Mermaid cube state-zero text admission, actual geometric approach/rolling pause, blue pad handoff, repeat roll clearing prior solidity and full-byte pit blocking through split/batched gameplay updates.");
    }
}

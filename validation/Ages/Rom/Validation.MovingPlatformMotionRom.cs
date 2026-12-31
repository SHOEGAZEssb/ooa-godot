
namespace Oracles;

public partial class ValidationRoot
{
    private void CompareMovingPlatformMotionRom()
    {
        var programs = new MovingPlatformDatabase(AgesGameContent.AssetRoot);
        int fixture = 0;
        // six mainData.s placements, plus the distinct dungeon1 programs.
        foreach (var c in new[] {
            (Room:0x6c,Sub:0x03,X:160,Y:88,Dungeon:4), (Room:0x6c,Sub:0x08,X:104,Y:40,Dungeon:4),
            (Room:0x74,Sub:0x11,X:112,Y:64,Dungeon:4), (Room:0x75,Sub:0x1a,X:168,Y:40,Dungeon:4),
            (Room:0x75,Sub:0x23,X:104,Y:72,Dungeon:4), (Room:0x75,Sub:0x29,X:104,Y:144,Dungeon:4),
            (Room:0x6c,Sub:0x03,X:160,Y:88,Dungeon:1), (Room:0x6c,Sub:0x08,X:104,Y:40,Dungeon:1),
            (Room:0x15,Sub:0x05,X:48,Y:144,Dungeon:1) })
        foreach (bool batch in RomHostSchedules(fixture++))
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(4,c.Room); _entities.Clear();
            _inventory.EquipA(0); _inventory.EquipB(0);
            Vector2 start = c.Room switch {0x6c=>new(40.25f,56.5f),0x74=>new(72.25f,72.5f),0x15=>new(168.25f,104.5f),_=>new(200.25f,40.5f)};
            _player.WarpTo(start); _player.Face(Vector2I.Down);
            FailIf(_collision.Collides(start) || _currentRoom.GetTerrainInfo(start).Hazard != HazardType.None,
                "Platform motion comparison must keep Link on the room's original safe shore.");
            // Dungeon1 cases declare the table selector, excluding the room's
            // dungeon lookup; all script bytes/branches execute native code.
            var platform = programs.Create(new(c.X,c.Y), c.Sub, c.Dungeon, _entities);
            _entities.AddEntity(platform);
            var seed = _random.CaptureState();
            var rom = new SomariaRom(_saveData,seed,_currentRoom,2,(int)start.X,(int)start.Y);
            rom.Word(0xd00c,(int)(start.X*256)); rom.Word(0xd00a,(int)(start.Y*256));
            rom.InitializeLinkGameplay(); rom.InitializeLinkWalkingAnimation(); rom[0xcc39] = (byte)c.Dungeon;
            rom[0xd240] = 1; rom[0xd241] = 0x79; rom[0xd242] = (byte)c.Sub;
            rom[0xd24b] = (byte)c.Y; rom[0xd24d] = (byte)c.X;
            _entities.ObjectGraphics.ClearResidentHeaders();
            int graphicsHeaders = _runtimeState.FieldAddress("wLoadedObjectGfx");
            for (int i = 0; i < 16; i++) rom[graphicsHeaders + i] = 0;
            byte header = InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot).Get(InteractionId.MovingPlatform, c.Sub & 7);
            var sounds = _sound.AttachPlayRequestAudit(); int update = 0,scriptStart = 0,instrumentPublication = 0;
            void Step(int count = 1) => StepGameplayUpdates(count,Vector2.Zero,batched:batch,afterUpdate:() => {
                rom.UpdateGameplay(0,0,0xff,_entities.FrameCounter,() => {
                    rom[0xcc8d] = (byte)instrumentPublication; rom[0xcc96] = (byte)instrumentPublication;
                });
                if (update == 0)
                    FailIf(!Enumerable.Range(0, 8).Any(slot => _runtimeState.ReadWramByte(graphicsHeaders + slot * 2) == header) ||
                        !Enumerable.Range(0, 8).Any(slot => rom[graphicsHeaders + slot * 2] == header),
                        "Native moving-platform initialization must load its original source header.");
                var captured = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][_entities.InteractionSlots.RequireIndex(platform)];
                foreach (var (field, expected) in new (string, int)[]
                {
                    ("enabled", rom[0xd240]), ("id", rom[0xd241]), ("subid", rom[0xd242]),
                    ("state", rom[0xd244]), ("substate", rom[0xd245]), ("counter1", rom[0xd246]),
                    ("speed", rom[0xd250]), ("var32", rom[0xd272]), ("related_obj2", rom.Word(0xd258)),
                    ("collision_radius_y", rom[0xd266]), ("collision_radius_x", rom[0xd267]),
                    ("visible_flags", rom[0xd25a]), ("x_fixed", rom.Word(0xd24c)), ("y_fixed", rom.Word(0xd24a))
                })
                    FailIf(!captured.fields.TryGetValue(field, out object? observed) || observed is null ||
                        Convert.ToInt32(observed) != expected, $"Actual Ages moving platform {field} differs.");
                if (platform.Moving)
                    FailIf(!captured.fields.TryGetValue("angle", out object? angle) ||
                        Convert.ToInt32(angle) != rom[0xd249], "Actual Ages moving platform angle differs.");
                if (scriptStart == 0) scriptStart = rom.Word(0xd258)-2;
                FailIf(platform.PrecisePosition != new Vector2(rom.Word(0xd24c)/256f,rom.Word(0xd24a)/256f) ||
                    platform.Counter != rom[0xd246] || platform.Moving != (rom[0xd245] != 0) || platform.Angle != rom[0xd249] ||
                    rom.Word(0xd258) != scriptStart+platform.Command*2 ||
                    platform.CollisionRadii != new Vector2(rom[0xd267],rom[0xd266]) ||
                    platform.LinkRiding != (rom[0xcc96] == 0xd2) || _entities.PlayerRidingObject != (rom[0xcc96] != 0) ||
                    _player.PrecisePosition != new Vector2(rom.Word(0xd00c)/256f,rom.Word(0xd00a)/256f) ||
                    !sounds.Requests.Where(cue=>cue != SoundId.SndText).SequenceEqual(rom.Sounds),
                    $"Platform room${c.Room:x2}, sub${c.Sub:x2}, dungeon${c.Dungeon:x2}, batch={batch}, update{update + 1}: counter={platform.Counter}/{rom[0xd246]}, command={platform.Command}/${rom.Word(0xd258):x4}, support={_entities.PlayerRidingObject}/{rom[0xcc96]:x2}, XY={platform.PrecisePosition}/{rom.Word(0xd24c)/256f},{rom.Word(0xd24a)/256f}, Link={_player.PrecisePosition}/{rom.Word(0xd00c)/256f},{rom.Word(0xd00a)/256f}.");
                update++;
                FailIf(RandomDiffers(seed, rom[0xff94], rom[0xff95], rom.RandomCalls),
                    "Native platform scripts must retain shared RNG order.");
            });
            _dialogue.ShowGameplayMessage("Pending platform",120); rom[0xcba0] = 1;
            Step(3); _dialogue.Close(); rom[0xcba0] = 0;
            FailIf(platform.Counter != 8 || platform.Command != 1,"State0 must install wait8 under text without claiming Link.");
            var instrument = _entities.PlayingInstrumentSource;
            try
            {
                // declare the instrument's publication; its parent/menu is
                // separately ROM-backed. Waiting remains eligible; moving holds.
                _entities.PlayingInstrumentSource = () => instrumentPublication; instrumentPublication = 1;
                Step(8); int counter = platform.Counter; Vector2 point = platform.PrecisePosition;
                Step(4);
                FailIf(!platform.Moving || platform.Counter != counter || platform.PrecisePosition != point,
                    "Instrument sentinel must allow wait completion and then retain movement/counter.");
            }
            finally { _entities.PlayingInstrumentSource = instrument; instrumentPublication = 0; }
            _dialogue.ShowGameplayMessage("Platform pause",120); rom[0xcba0] = 0x80;
            Step(3); _dialogue.Close(); rom[0xcba0] = 0;
            int previous = platform.Command; bool looped = false;
            for (int wait = 0; !looped && wait < 550; wait++)
            {
                Step(); looped = platform.Command < previous; previous = platform.Command;
            }
            FailIf(!looped,"Bounded native motion must complete the initial leg and one whole script loop.");
            Step(10);
            byte culled = NativeScrollDrawFlags(OracleGame.Ages, 2, rom[0xd25a],
                new Vector2(rom[0xd24d], rom[0xd24b]), new Vector2(512, 0), 0xd240);
            platform.ClearNativeScrollVisibility();
            FailIf(culled != 0 || platform.NativeVisibleFlags != culled || platform.Visible,
                "Ages platform must clear the full outgoing draw byte.");
            LoadValidationRoom(4,0x91);
            FailIf(_entities.Entities<MovingPlatformRoomEntity>().Count != 0 || _entities.PlayerRidingObject,
                "Room replacement must retire the platform and its shared rider publication.");
        }
    }
}

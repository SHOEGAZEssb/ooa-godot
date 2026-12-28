namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsRickyNorthRom()
    {
        const byte keep = 0x5c, north = 0x4c, hopDelay = 16;
        const int timeoutUpdates = 300, tollY = 44;
        // the last start is below the trigger and exercises the same exit without dialogue.
        foreach (var (source, y, expectedTexts) in new (byte, byte, int)[] { (keep, 88, 1), (north, 88, 1), (keep, 112, 0) })
        {
            var root = StartSeasonsAfterImpa(false);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                var memory = s.Memory;
                var start = new Vector2(104, y);
                s.Inventory.AssignAnimalCompanion(SpecialObjectId.Ricky);
                s.Save.WriteField("wRickyState", 0x80);
                s.Link.WarpTo(start);
                CompanionRuntimeState.BeginAnimalRide(memory, s.Save, SpecialObjectId.Ricky, start, ObjectDirection.Down);
                memory.SetWramByte(0xd139, hopDelay);
                memory.SetWramByte(0xd11a, 0x81);
                s.LoadRoom(source, 0);

                // permanent Ricky, grounded and ready to hop south.
                var rom = new BraceletRom(s.Room, start, ObjectDirection.Down, 0xff, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom.SetNativeByte(0xcc48, 0xd1);
                rom[0xd001] = 9;
                rom[0xd100] = 3; rom[0xd101] = SpecialObjectId.Ricky; rom[0xd104] = AnimalCompanionState.Riding;
                rom[0xd108] = ObjectDirection.Down;
                rom[0xd109] = 0xff; rom[0xd10b] = y; rom[0xd10d] = (byte)start.X;
                rom[0xd11a] = 0x81; rom[0xd126] = rom[0xd127] = 6;
                rom[0xd139] = hopDelay; rom[0xd13c] = 0xff;
                rom.SetNativeByte(0xcc4c, source);
                rom[0xcd00] = 1; rom[0xcd04] = 2; rom[0xcd0c] = 154; rom[0xcd0d] = 121;
                var objects = NativeObjectStreamDatabase.For(s.Rooms.AssetRoot);
                var graphics = new ScreenTransitionGraphicsDatabase(s.Rooms.AssetRoot);
                int Unique(OracleRoomData room) => graphics.ForTileset(room.TilesetId, room.TilesetStateModifier).Unique |
                    (room.LoadsUniqueGraphicsAfterScroll ? 0x80 : 0);
                if (source == keep) rom.ParseObjectAddress(objects.Root(0, source));

                int tick = 0, texts = 0;
                void Step(bool up)
                {
                    rom.UpdateLinkItems(++tick, up ? 0x40 : 0x80, interactions: true, parts: true);
                    rom.AdvanceScreenBoundary();
                    app.Step(1, up ? Vector2.Up : Vector2.Down);
                    var pos = CompanionRuntimeState.Read(memory).Position;
                    string context = $"Ricky from ${source:x2} Y={y} update {tick}";
                    FailIf(!s.Scrolling && s.Entities.ScreenTransitionsDisabled != (rom[0xcc91] != 0),
                        $"{context} hop transition lock differs from ROM ${rom[0xcc91]:x2}.");
                    FailIf(tick > timeoutUpdates || pos.X * 256 != rom.Word(0xd10c) || pos.Y * 256 != rom.Word(0xd10a) ||
                        s.Scrolling != (rom[0xcd00] == 4) || s.DisabledObjects != rom.ReadNativeByte(0xcca4) ||
                        memory.ReadField("wLinkForceState") != rom[0xcc4f] ||
                        s.Dialogue.IsOpen != (rom.ReadNativeByte(0xcba0) != 0),
                        $"{context} position {pos}/ROM ({rom.Word(0xd10c)/256f}, {rom.Word(0xd10a)/256f}), " +
                        $"scroll {s.Scrolling}/{rom[0xcd00]}, mask {s.DisabledObjects}/{rom.ReadNativeByte(0xcca4)}, " +
                        $"force {memory.ReadField("wLinkForceState")}/{rom[0xcc4f]}, text {s.Dialogue.IsOpen}/{rom.ReadNativeByte(0xcba0)}.");
                    if (!s.Dialogue.IsOpen) return;
                    FailIf(s.Dialogue.SourceTextId != 0x3f00 || rom.Word(0xcba2) != 0x4300, $"{context} missed toll.");
                    texts++;
                    s.Dialogue.Close();
                    rom.SetNativeByte(0xcba0, 0);
                }
                void Cross(bool up, int destination)
                {
                    int outgoing = Unique(s.Room);
                    while (!s.Scrolling) Step(up);
                    rom.SelectNextActiveRoom();
                    FailIf(rom[0xcc30] != destination || s.RoomId != destination || !s.Transitions.ScrollActive,
                        $"Ricky expected a scroll to ${destination:x2}, got ${s.RoomId:x2}/ROM ${rom[0xcc30]:x2}.");
                    var scroll = new ScrollRom(false, rom[0xcd02], rom.Word(0xd10c), rom.Word(0xd10a),
                        Unique(s.Room), outgoing, OracleGame.Seasons);
                    scroll[0xcc48] = 0xd1; scroll[0xd100] = 3; scroll[0xd101] = SpecialObjectId.Ricky;
                    scroll.Word(0xd10a, rom.Word(0xd10a));
                    scroll.Word(0xd10c, rom.Word(0xd10c));
                    rom.BeginScroll();
                    rom.CopyRoom(s.Room);
                    if (destination == keep) rom.ParseObjectAddress(objects.Root(0, destination));
                    do
                    {
                        rom.AdvanceInteractions(++tick);
                        scroll.Update();
                        app.Step(1, up ? Vector2.Up : Vector2.Down);
                        FailIf(s.Scrolling != (scroll[0xcd04] != 2) || tick > timeoutUpdates,
                            $"Ricky scroll to ${destination:x2} disagreed on update {tick}.");
                        var live = CompanionRuntimeState.Read(memory);
                        FailIf(live.XFixed != scroll.Word(0xd10c) || live.YFixed != scroll.Word(0xd10a),
                            $"Ricky scroll to ${destination:x2} live fixed-point slot differs at update {tick}.");
                    } while (s.Scrolling);
                    rom.FinishScroll();
                    rom.Word(0xd10a, scroll.Word(0xd10a));
                    rom.Word(0xd10c, scroll.Word(0xd10c));
                    rom[0xcd00] = 1; rom[0xcd04] = 2;
                    FailIf(CompanionRuntimeState.Read(memory).YFixed != rom.Word(0xd10a),
                        $"Ricky arrival in ${destination:x2} differs from ROM.");
                }

                Cross(false, source + 0x10);
                // entering $5c from the north, ride into the toll area before turning.
                if (source == north)
                    while (rom[0xd10b] < tollY) Step(false);
                Cross(true, source);
                Step(true);
                FailIf(texts != expectedTexts || !s.Link.CompanionRideActive || s.Link.CutsceneControlled,
                    $"Ricky failed to return north to ${source:x2} with {texts} toll messages, expected {expectedTexts}.");
            }
            finally { root.Free(); }
        }
    }
}

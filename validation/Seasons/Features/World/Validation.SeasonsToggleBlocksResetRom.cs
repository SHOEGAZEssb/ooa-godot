namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsToggleBlocksResetRom()
    {
        const int horon = 0xf7, subrosia = 0x72, toggle = 0xcc31, switches = 0xcc32;
        const byte initial = 0xa5, adjacent = 0x36, rewritten = 0x81;
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            var streams = NativeObjectStreamDatabase.For(s.Rooms.AssetRoot);
            Check(0, horon);
            Check(1, subrosia);
            Check(0, horon, scroll: true);

            void Check(int group, int room, bool scroll = false)
            {
                string at = $"Seasons ${group:x1}:${room:x2} $dc:$0b scroll={scroll}";
                // Leave outgoing slots empty so both parsers start at $d2.
                if (scroll) s.LoadRoom(0xf6, 0, spawn: false);
                s.Memory.SetField("wToggleBlocksState", initial);
                s.Memory.SetField("wSwitchState", adjacent);
                if (scroll)
                {
                    var edge = Enumerable.Range(1, 6).Select(row => new Vector2(153, row * 16 + 8))
                        .First(p => !s.Collision.Collides(p) && s.Room.GetTerrainInfo(p).Hazard == HazardType.None);
                    s.Link.WarpTo(edge);
                    s.Link.Face(Vector2I.Right);
                    for (int i = 0; i < 4 && !s.Scrolling; i++) app.Step(1, Vector2.Right);
                    FailIf(!s.Transitions.ScrollActive || s.RoomId != room,
                        $"{at}: east edge of $0:$f6 at {edge} did not start the scroll, Link {s.Link.Position}.");
                }
                else s.LoadRoom(room, 0, group: group);

                var rom = new BraceletRom(s.Room, s.Link.PrecisePosition, ObjectDirection.Right,
                    s.Inventory.ActiveRing, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom.SetNativeByte(s.Memory.FieldAddress("wActiveGroup"), (byte)group);
                rom.SetNativeByte(toggle, initial);
                rom.SetNativeByte(switches, adjacent);
                if (scroll) rom.BeginScroll();
                rom.ParseObjectAddress(streams.Root(group, room));
                int slot = Enumerable.Range(2, ObjectSlotPool.Capacity - 2).Single(i =>
                    rom[0xd041 + i * 256] == 0xdc && rom[0xd042 + i * 256] == 0x0b);
                int enabled = 0xd040 + slot * 256;
                var slots = s.Entities.InteractionSlots;
                FailIf(slots.Resolve(slot) is not SeasonsToggleBlocksResetRoomEntity { NativeInitializationPending: true } ||
                    rom[enabled] == 0 || s.Memory.ReadField("wToggleBlocksState") != initial || rom.ReadNativeByte(toggle) != initial,
                    $"{at}: expected pending reset in slot ${slot:x2} with toggle ${initial:x2} before dispatch.");
                Step(0);
                // A later orb write must survive the next pass after interactionDelete.
                s.Memory.SetField("wToggleBlocksState", rewritten);
                rom.SetNativeByte(toggle, rewritten);
                Step(rewritten);

                void Step(byte expected)
                {
                    rom.AdvanceInteractions(s.FrameCounter);
                    app.StepLogicalUpdates(1, Vector2.Zero);
                    byte actual = s.Memory.ReadField("wToggleBlocksState");
                    FailIf(rom[enabled] != 0 || slots.Resolve(slot) != null || actual != rom.ReadNativeByte(toggle) ||
                        actual != expected || s.Memory.ReadField("wSwitchState") != adjacent || rom.ReadNativeByte(switches) != adjacent,
                        $"{at}: slot ${slot:x2} expected free, toggle ${actual:x2}/${rom.ReadNativeByte(toggle):x2}, expected ${expected:x2}.");
                }
            }
        }
        finally { root.Free(); }
    }
}

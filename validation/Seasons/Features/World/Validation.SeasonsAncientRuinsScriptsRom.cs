namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsAncientRuinsStaircasesRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            foreach (var (room, subid, position, otherRoom) in new (int, int, byte, int)[]
                { (0xaa, 1, 0x07, 0xbc), (0xac, 2, 0x01, 0xbe) })
            {
                s.Save.SetRoomFlag(4, room, 0x80, false);
                s.Save.SetRoomFlag(4, otherRoom, 0x80, false);
                s.DebugTravel(4, room);
                s.Link.WarpTo(new(120, 88));
                s.Memory.SetField("wDisabledObjects", 4);
                s.Memory.SetField("wToggleBlocksState", 0);
                s.Entities.WriteActiveTriggers(0);
                var slot = s.Entities.InteractionSlots.OccupiedSlots().Single(x => x.Entity is SeasonsDungeonScriptRoomEntity);
                int at = 0xd040 + slot.Index * 256;
                var native = new BraceletRom(s.Room, s.Link.Position, 0, s.Inventory.ActiveRing, game: OracleGame.Seasons);
                native.LoadSave(s.Save);
                native.LoadDungeon(6);
                native[0xcc49] = 4;
                native[0xcc4c] = (byte)room;
                native[0xcd00] = 1;
                native[at] = 1;
                native[at + 1] = InteractionId.DungeonScript;
                native[at + 2] = (byte)subid;
                var point = OracleRoomData.MetatileCenter(position);
                native[at + 0x0b] = (byte)point.Y;
                native[at + 0x0d] = (byte)point.X;
                // The orb or switch signal must first be present in the
                // actual room state, not inferred from the reference.
                for (int tick = 0; tick < 40; tick++)
                {
                    if (tick == 6)
                    {
                        if (subid == 1) s.Memory.SetField("wToggleBlocksState", 1);
                        else s.Entities.WriteActiveTriggers(1);
                    }
                    native.SetNativeByte(s.Memory.FieldAddress("wToggleBlocksState"), s.Memory.ReadField("wToggleBlocksState"));
                    native.SetNativeByte(s.Memory.FieldAddress("wActiveTriggers"), (byte)s.Entities.ActiveTriggers);
                    native.AdvanceInteractions(s.FrameCounter);
                    app.Step(1, Vector2.Zero, batched: batched);
                    FailIf(s.Room.Layout[position] != native[0xcf00 + position] ||
                        s.Save.GetRoomFlags(4, room) != native.ReadNativeByte(0xc900 + room) ||
                        s.Save.GetRoomFlags(4, otherRoom) != native.ReadNativeByte(0xc900 + otherRoom),
                        $"D6 ${room:x2}, update {tick}: tile {s.Room.Layout[position]:x2}/{native[0xcf00 + position]:x2}, " +
                        $"flags {s.Save.GetRoomFlags(4, room):x2}/{native.ReadNativeByte(0xc900 + room):x2}, " +
                        $"upper floor {s.Save.GetRoomFlags(4, otherRoom):x2}/{native.ReadNativeByte(0xc900 + otherRoom):x2}.");
                }
                FailIf(s.Room.Layout[position] != 0x46 || !s.Save.HasRoomFlag(4, room, 0x80) ||
                    !s.Save.HasRoomFlag(4, otherRoom, 0x80), $"D6 ${room:x2}: staircase and both flags must publish.");
            }
        });
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsAncientRuinsMovingPlatformsRom() =>
        ValidateSeasonsMovingPlatformsRom(6, 4, [(0xad, 7), (0xb4, 2)]);

    [Godot.IgnoreMember]
    private void ValidateSeasonsExplorersCryptMovingPlatformsRom() =>
        ValidateSeasonsMovingPlatformsRom(7, 5, [(0x39, 1), (0x3c, 1), (0x40, 1), (0x44, 1), (0x47, 1), (0x57, 1)]);

    [Godot.IgnoreMember]
    private void ValidateSeasonsMovingPlatformsRom(int dungeon, int group, (int Room, int Count)[] cases)
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            foreach (var (room, count) in cases)
            {
                s.DebugTravel(group, room);
                s.Memory.SetField("wDisabledObjects", 4);
                s.Link.WarpTo(new(24, 24));
                var slots = s.Entities.InteractionSlots.OccupiedSlots()
                    .Where(x => x.Entity.PresentationNode is MovingPlatformRoomEntity).ToArray();
                FailIf(slots.Length != count, $"D{dungeon} ${room:x2}: platform placement count.");
                var native = new BraceletRom(s.Room, s.Link.Position, 0, s.Inventory.ActiveRing, game: OracleGame.Seasons);
                native.LoadSave(s.Save);
                native.SetNativeByte(s.Memory.FieldAddress("wDungeonIndex"), (byte)dungeon);
                foreach (var slot in slots)
                {
                    var actor = (MovingPlatformRoomEntity)slot.Entity.PresentationNode!;
                    int at = 0xd040 + slot.Index * 256;
                    native[at] = 1;
                    native[at + 1] = InteractionId.MovingPlatform;
                    native[at + 2] = (byte)actor.RawSubId;
                    native.Word(at + 10, (int)(actor.Position.Y * 256));
                    native.Word(at + 12, (int)(actor.Position.X * 256));
                }
                // 600 updates cover both halves and wrap of the shared
                // platform 08/09 loop, including the entry before its start.
                for (int tick = 0; tick < 600; tick++)
                {
                    native.AdvanceInteractions(s.FrameCounter);
                    app.Step(1, Vector2.Zero, batched: batched);
                    foreach (var slot in slots)
                    {
                        var actor = (MovingPlatformRoomEntity)slot.Entity.PresentationNode!;
                        int at = 0xd040 + slot.Index * 256;
                        var position = new Vector2(native.Word(at + 12), native.Word(at + 10)) / 256;
                        FailIf(actor.PrecisePosition != position || actor.Counter != native[at + 6] ||
                            actor.Angle != native[at + 9] || actor.Speed != native[at + 0x10] ||
                            actor.Moving != (native[at + 5] != 0),
                            $"D{dungeon} ${room:x2}: platform ${actor.RawSubId:x2} update {tick}, XY {actor.PrecisePosition}/{position}, counter {actor.Counter}/{native[at + 6]}.");
                    }
                }
            }
        });
    }
}

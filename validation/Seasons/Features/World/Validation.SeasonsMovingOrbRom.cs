namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsAncientRuinsMovingOrbsRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            foreach (var (room, count) in new[] { (0xc0, 1), (0xd1, 3), (0xd6, 1) })
            {
                s.DebugTravel(4, room);
                s.Link.WarpTo(new(120, 88));
                s.Memory.SetField("wDisabledObjects", 4);
                var slots = s.Entities.PartSlots.OccupiedSlots().Where(slot => slot.Entity.Node is MovingOrbRoomEntity).ToArray();
                FailIf(slots.Length != count, $"Ancient Ruins room {room:x2}: expected {count} original moving orbs.");
                var native = SharedNativeEnemyReference(s.Rooms, s.Link, EnemyId.BladeTrap);
                native.LoadDungeon(6);
                native.SetNativeByte(s.Memory.FieldAddress("wToggleBlocksState"), s.Memory.ReadField("wToggleBlocksState"));
                // Use the physical declared orb slots from the real room; the
                // native movement script reads each original subid and position.
                foreach (var slot in slots)
                {
                    var orb = (MovingOrbRoomEntity)slot.Entity.Node;
                    int at = 0xd0c0 + slot.Index * 256;
                    native[at] = 1;
                    native[at + 1] = PartId.MovingOrb;
                    native[at + 2] = (byte)orb.SourceSubId;
                    native[at + 3] = (byte)orb.NativeToggleMask;
                    native[at + 11] = (byte)orb.Position.Y;
                    native[at + 13] = (byte)orb.Position.X;
                }
                var states = new HashSet<int>();
                for (int tick = 0; tick < 240; tick++)
                {
                    app.Step(1, Vector2.Zero, batched: batched);
                    native.AdvanceParts();
                    foreach (var slot in slots)
                    {
                        var orb = (MovingOrbRoomEntity)slot.Entity.Node;
                        int at = 0xd0c0 + slot.Index * 256;
                        var expected = new Vector2(native.Word(at + 12), native.Word(at + 10)) / 256;
                        FailIf(orb.State != native[at + 4] || orb.Position != expected || orb.Palette != (native[at + 0x1c] & 7),
                            $"D6 orb {orb.SourceSubId:x2} in {room:x2}, update {tick}: state {orb.State}/{native[at+4]}, XY {orb.Position}/{expected}, palette {orb.Palette}/{native[at+0x1c]&7}.");
                        states.Add(orb.State);
                    }
                }
                FailIf(!states.Contains(9) || !states.Contains(11) || !states.Contains(12),
                    $"D6 room {room:x2}: right, left and wait source states must all execute.");
            }
        });
    }
}

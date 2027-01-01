namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsAncientRuinsCannonArrowRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.DebugTravel(4, 0xc9);
            s.Link.WarpTo(new(120, 88));
            s.Memory.SetField("wDisabledObjects", 4);
            var world = s.Entities;
            var cannons = world.PartSlots.OccupiedSlots().Where(slot => slot.Entity.Node is CannonArrowShooterRoomEntity).ToArray();
            FailIf(cannons.Length != 2, "D6 room c9 must contain the two original cannons.");
            var native = SharedNativeEnemyReference(s.Rooms, s.Link, EnemyId.BladeTrap);
            native.LoadDungeon(6);
            native[0xcc49] = 4;
            native[0xcc4c] = 0xc9;
            native[0xcd00] = 1;
            native.SetNativeByte(s.Memory.FieldAddress("wDisabledObjects"), 4);
            // Replay the real room stream, including its initial enemy visits.
            // Even while enemy movement is disabled, state zero consumes RNG
            // before the canon's physical PART visit.
            native.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(4, 0xc9));
            var seed = world.Random.CaptureState();
            native[0xff94] = seed.Rng1;
            native[0xff95] = seed.Rng2;
            var observed = new HashSet<int>();
            for (int tick = 0; tick < 240; tick++)
            {
                native[0xffa8] = (byte)(-(int)world.ToScreen(Vector2.Zero).Y);
                native[0xffaa] = (byte)(-(int)world.ToScreen(Vector2.Zero).X);
                native[0xffae] = native[0xd00b] = (byte)s.Link.Position.Y;
                native[0xffaf] = native[0xd00d] = (byte)s.Link.Position.X;
                s.Inventory.RefillHealth();
                app.Step(1, Vector2.Zero, batched: batched);
                native.AdvanceEnemies(s.FrameCounter);
                native.AdvanceParts();
                foreach (var slot in cannons)
                {
                    var cannon = (CannonArrowShooterRoomEntity)slot.Entity.Node;
                    int at = 0xd0c0 + slot.Index * 256;
                    byte packed = (byte)s.Room.GetPackedPosition(cannon.Position);
                    FailIf(cannon.State != native[at + 4] || cannon.Counter != native[at + 6] || cannon.Angle != native[at + 9] ||
                        cannon.Visible != ((native[at + 0x1a] & 0x80) != 0) ||
                        s.Room.ReadNativeCollisionByte(packed, s.Memory) != native.ReadNativeByte(0xce00 + packed),
                        $"Cannon {slot.Index}, update {tick}: state {cannon.State}/{native[at+4]}, counter {cannon.Counter}/{native[at+6]}, angle {cannon.Angle}/{native[at+9]}, RNG {world.Random.CaptureState().Rng1:x2}{world.Random.CaptureState().Rng2:x2}/{native[0xff94]:x2}{native[0xff95]:x2}.");
                    observed.Add(cannon.Counter);
                }
            }
            FailIf(observed.Count < 32, "The cannon should consume its source countdown and repeatedly reload it.");
        });
    }
}

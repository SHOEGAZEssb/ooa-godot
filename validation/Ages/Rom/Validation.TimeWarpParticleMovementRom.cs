namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateTimeWarpParticleMovementRom()
    {
        WithGameplayCheckpoint(OracleGame.Ages, (root, _) =>
        {
            root.LoadDebugRoom(0, 0x98);
            var session = root._gameplaySession!;
            var entities = session.Entities;
            var player = root._scene.Player;
            var memory = session.Rooms.RuntimeState;
            var data = new TimeWarpEffectDatabase();
            // isolate a real PART visit between allocation by the source
            // interaction and subsequent interaction dispatch. Native inputs
            // come from the three speed operands in timewarp.s, not the port.
            foreach (var (index, speed, offset, subid) in new[] {
                (0, 0x64, -4, 0), (1, 0x6e, 9, 3), (2, 0x5a, -9, 2) })
            {
                entities.Clear();
                var effect = new TimeWarpEffect(entities, data, new Vector2(80, 8), true, 0);
                var primary = entities.EntityAdapters<TimeWarpInteractionRoomEntity>().Single();
                primary.Position = new Vector2(80, 8);
                var beam = effect.SpawnBeam(primary)!;
                effect.SpawnParticle(primary, beam, data.Particles[index]);
                var particle = entities.EntityAdapters<TimeWarpParticleRoomEntity>().Single();
                var native = new BraceletRom(session.Rooms.CurrentRoom, new Vector2(80, 8), 0, 0xff);
                int beamAddress = 0xd040 + entities.InteractionSlots.RequireIndex(beam) * 256;
                int address = 0xd0c0 + entities.PartSlots.RequireIndex(particle) * 256;
                native[beamAddress] = 1;
                native[address] = 1;
                native[address + 1] = 0x2b;
                native[address + 2] = (byte)subid;
                native[address + 0x10] = (byte)speed;
                native.Word(address + 0x16, beamAddress);
                native.Word(address + 10, 8 * 256);
                native.Word(address + 12, (80 + offset) * 256);
                for (int i = 0; i < 4; i++)
                {
                    memory.SetField("wTmpcec0", 0xa5, i);
                    native[0xcec0 + i] = 0xa5;
                }
                int visits = 0;
                while (native[address] != 0 && visits++ < 32)
                {
                    particle.UpdateFrame(new RoomEntityFrame(player, visits, false), []);
                    native.AdvanceParts();
                    for (int i = 0; i < 4; i++)
                        FailIf(memory.ReadField("wTmpcec0", i) != native[0xcec0 + i],
                            $"PART $2b speed ${speed:x2} visit {visits}: velocity scratch byte {i} differs.");
                    FailIf(particle.Finished != (native[address] == 0) ||
                        !particle.Finished && (particle.PrecisePosition !=
                            new Vector2(native.Word(address + 12) / 256f, native.Word(address + 10) / 256f) ||
                            particle.VisibleFlags != native[address + 0x1a]),
                        $"PART $2b speed ${speed:x2} visit {visits}: movement, visibility or deletion differs.");
                }
                FailIf(!particle.Finished || native[address] != 0, "PART $2b must delete at its top edge.");
            }
        });
    }
}

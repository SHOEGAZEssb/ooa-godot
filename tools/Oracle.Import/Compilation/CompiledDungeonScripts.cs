using System.Buffers.Binary;
using Oracle.Core;

namespace Oracle.Import;

/// <summary>Translate the supported common dungeon opcodes rather than encoding a script per room.</summary>
internal static class CompiledDungeonScripts
{
    internal static DungeonScriptCatalog Import(byte[] rom, Game game)
    {
        var (bank, drop, reveal) = game switch
        {
            Game.Ages => (0x0c, 0x4683, 0x4689),
            Game.Seasons => (0x0b, 0x466c, 0x4672),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        var programs = new Dictionary<RoomScriptKey, DungeonScriptDefinition>
        {
            [new(0x12, 1)] = new(Decode(rom, bank, drop)),
            [new(0x12, 2)] = new(Decode(rom, bank, reveal)),
        };
        if (game == Game.Ages)
        {
            // Interaction $20 dispatches by native dungeon index before reading its subtype.
            // Import only decoded native programs and their validated dispatch entries.
            foreach (var (dungeon, subtype, expected) in new (byte, byte, ushort)[]
            {
                (0, 0, 0x4b6c), (13, 0, 0x4b6c), (0, 1, 0x4b78), (0, 2, 0x4b84), (13, 1, 0x4b78), (13, 2, 0x4b84), (2, 1, 0x4c0d),
            })
            {
                const int codeBank = (8 - 1) * 0x4000;
                var list = BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(codeBank + 0x4c2c + dungeon * 2, 2));
                var address = BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(codeBank + list + subtype * 2, 2));
                if (address != expected)
                    throw new InvalidDataException("Ages: unexpected dungeon interaction script dispatch.");
                programs.Add(new(0x20, subtype, dungeon), new(Decode(rom, bank, address)));
            }
        }
        if (game == Game.Seasons)
        {
            var handler = rom.AsSpan(0x2644e, 0x37);
            var pair = handler.IndexOf(new byte[] { 0xcc, 0xfe, 0x2b, 0x28, 0x03, 0xfe, 0x2a });
            var count = handler.IndexOf(new byte[] { 0x7d, 0xfe, 0x73, 0x30, 0x01 });
            var dispatch = handler.IndexOf(new byte[] { 0x21, 0xf3, 0x66, 0xcd, 0xfe, 0x24 });
            if (pair < 0 || count < 0 || dispatch < 0)
                throw new InvalidDataException("Unexpected original statue-spin interaction.");
            var pattern = new SpinTilePattern(handler[pair + 2], handler[pair + 6], (byte)(handler[count + 2] - 0x6f));
            var program = Decode(rom, bank, 0x66f3, immediatePuff: true,
                new(SceneOp.EndIfRoomFlags, Value: 0x20),
                new(SceneOp.AwaitCondition, Value: DungeonScriptDefinition.SpinCondition));
            programs.Add(new(0x6b, 0x0e), new(program, pattern));
        }
        CompiledTorchRevealScripts.Import(rom, game, programs);
        return new(game, programs);
    }

    private static SceneProgram Decode(byte[] rom, int bank, int address, bool immediatePuff = false, params SceneInstruction[] initial)
    {
        ReadOnlySpan<byte> delays = [1, 4, 8, 10, 15, 20, 30, 40, 60, 90, 120, 180, 240];
        var program = new List<SceneInstruction>(initial);
        byte Read()
        {
            if (address >= 0x8000)
                throw new InvalidDataException("Dungeon script exceeded its ROM bank.");
            return rom[(bank - 1) * 0x4000 + address++];
        }
        void Apply(RoomSceneEffect effect, ushort value = 0, bool yield = false)
        {
            program.Add(new(SceneOp.ApplyRoomEffect, Value: value, RoomEffect: effect));
            if (yield)
                program.Add(new(SceneOp.Yield));
        }

        for (var budget = 32; budget > 0; budget--)
        {
            var opcode = Read();
            switch (opcode)
            {
                case 0:
                    program.Add(new(SceneOp.End));
                    return new(program.ToArray());
                case 0x80 when Read() == 0xff:
                    Apply(RoomSceneEffect.IncrementState, yield: true);
                    break;
                case 0x8d:
                    Apply(RoomSceneEffect.SetCollisionRadii, (ushort)((Read() << 8) | Read()));
                    break;
                case 0xbd:
                case 0xbe:
                    Apply(RoomSceneEffect.SetControlLock, (ushort)(opcode == 0xbd ? 1 : 0));
                    break;
                case 0xb1:
                    Apply(RoomSceneEffect.OrRoomFlags, Read(), yield: true);
                    break;
                case 0xd5 when Read() == 0xa0 && Read() == 0xcc:
                    program.Add(new(SceneOp.AwaitTriggerValue, Value: Read()));
                    break;
                case 0xcd:
                    program.Add(new(SceneOp.EndIfRoomFlags, Value: 0x20));
                    break;
                case 0xcf:
                    program.Add(new(SceneOp.EndIfRoomFlags, Value: 0x80));
                    break;
                case 0xd2:
                    program.Add(new(SceneOp.AwaitEnemyCount, Value: 0));
                    break;
                case 0xdd:
                    Apply(RoomSceneEffect.SpawnTreasure, (ushort)((Read() << 8) | Read()), yield: true);
                    break;
                case 0xe2:
                    Apply(RoomSceneEffect.SpawnPuff,
                        immediatePuff ? (ushort)1 : (ushort)0, yield: true);
                    break;
                case 0xe3:
                    Apply(RoomSceneEffect.PlaySound, Read(), yield: true);
                    break;
                case 0xe8:
                    Apply(RoomSceneEffect.SetTile, Read());
                    break;
                case >= 0xf0 and <= 0xfc:
                    // The trigger-driven reveal starts its delay on the update after creating the puff.
                    if (program.Any(step => step.Op == SceneOp.AwaitTriggerValue))
                        program.Add(new(SceneOp.Yield));
                    program.Add(new(SceneOp.WaitFrames, Value: delays[opcode - 0xf0]));
                    break;
                default:
                    throw new InvalidDataException($"Unsupported dungeon script opcode ${opcode:x2}.");
            }
        }
        throw new InvalidDataException("Unterminated shared dungeon script.");
    }
}

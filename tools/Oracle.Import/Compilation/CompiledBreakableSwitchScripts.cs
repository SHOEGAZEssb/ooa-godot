using System.Buffers.Binary;
using Oracle.Core;

namespace Oracle.Import;

/// <summary>Translate the native weapon-triggered crystal interaction to shared room event opcodes.</summary>
internal static class CompiledBreakableSwitchScripts
{
    internal static BreakableSwitchScripts? Import(byte[] rom, Game game)
    {
        if (game != Game.Ages)
            return null;

        var handler = 7 * 0x4000 + 0x4e5d;
        var part = 0x10 * 0x4000 + 0x5ff6;
        if (rom[handler + 0x17] != 0xe6 || rom[part + 0x38] != 0x36)
            throw new InvalidDataException("Unexpected breakable switch dispatch in the pinned ROM.");
        var onBreak = PointerAfter(handler, [0x21, 0x8e, 0x4c, 0xcd, 0x44, 0x25]);
        var onComplete = PointerAfter(handler, [0x21, 0x9e, 0x4c, 0xcd, 0x44, 0x25]);
        return new(0x24, 0x21, 0x0d, rom[handler + 0x18], rom[part + 0x39], 0x0f, Decode(onBreak), Decode(onComplete));

        int PointerAfter(int start, ReadOnlySpan<byte> signature)
        {
            var index = rom.AsSpan(start, 0x72).IndexOf(signature);
            if (index < 0)
                throw new InvalidDataException("Missing native breakable switch script pointer.");
            return BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(start + index + 1, 2));
        }

        SceneProgram Decode(int address)
        {
            byte Read() => rom[0x0b * 0x4000 + address++];
            var steps = new List<SceneInstruction>();
            void Apply(RoomSceneEffect effect, ushort value, bool yields = false)
            {
                steps.Add(new(SceneOp.ApplyRoomEffect, Value: value, RoomEffect: effect));
                if (yields)
                    steps.Add(new(SceneOp.Yield));
            }

            ReadOnlySpan<byte> waits = [1, 4, 8, 10, 15, 20, 30, 40, 60, 90, 120, 180, 240];
            for (var budget = 32; budget > 0; budget--)
            {
                var opcode = Read();
                switch (opcode)
                {
                    case 0:
                    case 0x80 when Read() == 0xff:
                        steps.Add(new(SceneOp.End));
                        return new(steps.ToArray());
                    case 0xbd:
                    case 0xbe:
                        Apply(RoomSceneEffect.SetControlLock, (ushort)(opcode == 0xbd ? 1 : 0));
                        break;
                    case 0xe3:
                        Apply(RoomSceneEffect.PlaySound, Read(), yields: true);
                        break;
                    case 0xea:
                        Apply(RoomSceneEffect.ShakeScreenX, Read(), yields: true);
                        break;
                    case 0x98:
                        steps.Add(new(SceneOp.ShowText, Value: (ushort)(Read() << 8 | Read())));
                        break;
                    case 0xb1:
                        Apply(RoomSceneEffect.OrRoomFlags, Read(), yields: true);
                        break;
                    case 0xb6:
                        Apply(RoomSceneEffect.SetStoryFlag, Read());
                        break;
                    case 0xe0 when (Read() | Read() << 8) == 0x4fa3:
                        // The native helper restores room input and releases both warp gates.
                        Apply(RoomSceneEffect.SetControlLock, 0);
                        break;
                    case >= 0xf0 and <= 0xfc:
                        steps.Add(new(SceneOp.WaitFrames, Value: waits[opcode - 0xf0]));
                        break;
                    default:
                        throw new InvalidDataException($"Unsupported breakable switch opcode ${opcode:x2}.");
                }
            }
            throw new InvalidDataException("Unterminated breakable switch script.");
        }
    }
}

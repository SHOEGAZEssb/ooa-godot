using System.Buffers.Binary;
using Oracle.Core;

namespace Oracle.Import;

/// <summary>Translate the native room-counter gate and shared chest reveal routine.</summary>
internal static class CompiledTorchRevealScripts
{
    internal static void Import(byte[] rom, Game game, Dictionary<RoomScriptKey, DungeonScriptDefinition> programs)
    {
        var (dungeon, dispatch, bank, torchCounter) = game switch
        {
            Game.Ages => (3, 0x4c2c, 0x0c, 0xcc8f),
            Game.Seasons => (4, 0x5311, 0x0b, 0xcca9),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        var code = (8 - 1) * 0x4000;
        var list = ReadWord(code + dispatch + dungeon * 2);
        var script = ReadWord(code + list + 4); // Native dungeon script interaction $20, subtype 2.
        var start = (bank - 1) * 0x4000 + script;
        const int CheckMemory = 0xd5;
        const int StopIfItem = 0xcd;
        var steps = new List<SceneInstruction>();
        if (rom[start] == StopIfItem && rom[start + 1] == CheckMemory)
        {
            steps.Add(new(SceneOp.EndIfRoomFlags, Value: 0x20));
            AddCounter(start + 1);
            start += 5;
        }
        else if (rom[start] == 0xb0 && rom[start + 4] == CheckMemory && rom[start + 8] == 0xb1 &&
            rom[start + 1] == rom[start + 9] && rom[start + 10] == 0xf2 && rom[start + 11] == StopIfItem &&
            ReadWord(start + 2) == script + 11)
        {
            var flag = rom[start + 1];
            steps.Add(new(SceneOp.BranchOnRoomFlags, Value: flag, Target: 6));
            AddCounter(start + 4);
            steps.Add(new(SceneOp.ApplyRoomEffect, Value: flag, RoomEffect: RoomSceneEffect.OrRoomFlags));
            steps.Add(new(SceneOp.Yield));
            steps.Add(new(SceneOp.WaitFrames, Value: 8));
            steps.Add(new(SceneOp.EndIfRoomFlags, Value: 0x20));
            start += 12;
        }
        else
            throw new InvalidDataException($"{game}: unsupported native torch reward gate.");

        // Native script jumps encode the high byte first as the opcode.
        var reveal = (bank - 1) * 0x4000 + (rom[start] << 8 | rom[start + 1]);
        if (rom[reveal] != 0xe3 || rom[reveal + 2] != 0xe2 || rom[reveal + 3] != 0xf4 ||
            rom[reveal + 4] != 0xe8 || rom[reveal + 6] != 0)
            throw new InvalidDataException($"{game}: unsupported native torch reward presentation.");
        steps.Add(new(SceneOp.ApplyRoomEffect, Value: rom[reveal + 1], RoomEffect: RoomSceneEffect.PlaySound));
        steps.Add(new(SceneOp.Yield));
        steps.Add(new(SceneOp.ApplyRoomEffect, RoomEffect: RoomSceneEffect.SpawnPuff));
        steps.Add(new(SceneOp.Yield));
        steps.Add(new(SceneOp.WaitFrames, Value: 15));
        steps.Add(new(SceneOp.ApplyRoomEffect, Value: rom[reveal + 5], RoomEffect: RoomSceneEffect.SetTile));
        steps.Add(new(SceneOp.End));
        programs.Add(new(0x20, 2, (byte)dungeon), new(new(steps.ToArray())));

        void AddCounter(int at)
        {
            if (ReadWord(at + 1) != torchCounter)
                throw new InvalidDataException($"{game}: torch reward reads the wrong native counter.");
            steps.Add(new(SceneOp.AwaitLitTorches, Value: rom[at + 3]));
            steps.Add(new(SceneOp.Yield));
        }

        ushort ReadWord(int at) => BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(at, 2));
    }
}

namespace Oracles;

// bank0.interactionRunSimpleScript. The calling interaction owns counter1 and
// decides whether to resume on the decrement to zero or on the next visit.
internal sealed class SimpleScriptRunner(OracleRoomData room, string program, Func<long> tick,
    Action tileChanged, Action<int> sound, Func<byte, byte, bool> setTile)
{
    private enum Opcode { End, Wait, PlaySound, SetTile, Interleave, SetRow, InterleaveRow = 7 }
    private readonly record struct Command(Opcode Code, byte A, byte B, byte C, byte D);
    private readonly IReadOnlyList<Command> _commands = Load(room.AssetRoot, program);
    private int _pc;

    private static IReadOnlyList<Command> Load(string root, string name)
    {
        var table = GeneratedTable.Load(root + $"objects/{name}.tsv",
            new("Native simple script", GeneratedTableKeySemantics.Unique,
                ["order", "opcode", "a", "b", "c", "d", "source"], ["order"], headerRequired: true));
        var commands = new List<Command>();
        foreach (var row in table.Rows)
        {
            if (row.UnsignedDecimal(0) != commands.Count)
                throw row.Invalid(0, "contiguous simple-script command order");
            var code = (Opcode)row.Decimal(1, 0, (int)Opcode.InterleaveRow);
            if (!Enum.IsDefined(code) || (code == Opcode.End) != (commands.Count == table.Rows.Count - 1))
                throw row.Invalid(1, "a supported simple command with ss_end only at the end");
            byte Operand(int index) => (byte)row.Decimal(index, 0, byte.MaxValue);
            commands.Add(new(code, Operand(2), Operand(3), Operand(4), (byte)row.Decimal(5, 0, 3)));
            row.RequiredString(6);
        }
        if (commands.Count == 0) throw new InvalidOperationException($"{name}: missing simple script.");
        return commands;
    }

    internal bool Advance(out int delay)
    {
        delay = 0;
        while (_pc < _commands.Count)
        {
            var command = _commands[_pc++];
            switch (command.Code)
            {
                case Opcode.End: return true;
                case Opcode.Wait:
                    delay = command.A;
                    return false;
                case Opcode.PlaySound:
                    sound(command.A);
                    return false; // playSound clears carry, yielding the script.
                case Opcode.SetTile:
                    Write(command.A, command.B);
                    break;
                case Opcode.Interleave:
                    Interleave(command.A, command.B, command.C, command.D);
                    break;
                case Opcode.SetRow:
                case Opcode.InterleaveRow:
                    for (int i = 0; i < command.A; i++)
                    {
                        byte position = checked((byte)(command.B + i));
                        if (command.Code == Opcode.SetRow) Write(position, command.C);
                        else Interleave(position, room.GetPackedStorageMetatile(position), command.C, command.D);
                    }
                    break;
            }
        }
        throw new InvalidOperationException($"{program}: simple script ran past ss_end.");
    }

    private void Write(byte position, byte tile)
    {
        if (setTile(position, tile)) tileChanged();
    }

    private void Interleave(byte position, byte first, byte second, byte direction)
    {
        room.SetInterleavedMetatile(OracleRoomData.MetatileCenter(position),
            first, second, direction, tick(), writeLayout: false);
        tileChanged();
    }
}

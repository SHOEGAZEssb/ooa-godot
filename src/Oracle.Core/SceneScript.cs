namespace Oracle.Core;

[Flags]
public enum SceneSignal : byte { None = 0, EncounterFinished = 1 }

public enum SceneOp : byte { AwaitSignal, AwaitOutside, WaitFrames, ShowText, End, PublishMapAdvice, BranchOnEnemyCount, Jump, AwaitEnemyCount }

public readonly record struct SceneBounds(byte Left, byte Top, byte Width, byte Height)
{
    internal bool IsValid => Width != 0 && Height != 0 && Left + Width <= 256 && Top + Height <= 256;

    internal bool Contains(WalkingPosition position)
        => unchecked((byte)((position.X >> 8) - Left)) < Width &&
           unchecked((byte)((position.Y >> 8) - Top)) < Height;
}

public readonly record struct SceneInstruction(SceneOp Op, SceneSignal Signal = SceneSignal.None,
    SceneBounds Bounds = default, ushort Value = 0, byte Target = 0);

/// <summary>Validated instructions separate from the systems that implement their effects.</summary>
public sealed class SceneProgram
{
    private readonly SceneInstruction[] _instructions;
    internal SceneInstruction this[int index] => _instructions[index];
    public IEnumerable<ushort> TextIds => _instructions.Where(command => command.Op == SceneOp.ShowText).Select(command => command.Value);

    internal bool IsImmediateConversation(ushort text)
        => _instructions.Length >= 2 && _instructions[^2] is { Op: SceneOp.ShowText } show && show.Value == text &&
            _instructions[..^2].All(command => command.Op == SceneOp.PublishMapAdvice);

    public SceneProgram(params SceneInstruction[] instructions)
    {
        if (instructions.Length is 0 or > 64 || instructions[^1].Op != SceneOp.End ||
            instructions[..^1].Any(command => command.Op == SceneOp.End) || instructions.Any(command => !Valid(command, instructions.Length)))
            throw new InvalidDataException("Invalid event script program.");
        _instructions = [.. instructions];
    }

    private static bool Valid(SceneInstruction command, int length) => command.Op switch
    {
        SceneOp.AwaitSignal => command.Signal is SceneSignal.EncounterFinished,
        SceneOp.AwaitOutside => command.Bounds.IsValid,
        SceneOp.WaitFrames or SceneOp.ShowText => command.Value != 0,
        SceneOp.PublishMapAdvice or SceneOp.AwaitEnemyCount => command.Value <= byte.MaxValue,
        SceneOp.BranchOnEnemyCount => command.Value <= byte.MaxValue && command.Target < length,
        SceneOp.Jump => command.Target < length,
        SceneOp.End => true,
        _ => false,
    };

    internal void Write(BinaryWriter writer)
    {
        writer.Write((byte)_instructions.Length);
        foreach (var instruction in _instructions)
        {
            writer.Write((byte)instruction.Op);
            switch (instruction.Op)
            {
                case SceneOp.AwaitSignal:
                    writer.Write((byte)instruction.Signal);
                    break;
                case SceneOp.AwaitOutside:
                    var bounds = instruction.Bounds;
                    writer.Write(new[] { bounds.Left, bounds.Top, bounds.Width, bounds.Height });
                    break;
                case SceneOp.WaitFrames or SceneOp.ShowText or SceneOp.PublishMapAdvice or SceneOp.AwaitEnemyCount:
                    writer.Write(instruction.Value);
                    break;
                case SceneOp.BranchOnEnemyCount:
                    writer.Write((byte)instruction.Value);
                    writer.Write(instruction.Target);
                    break;
                case SceneOp.Jump:
                    writer.Write(instruction.Target);
                    break;
            }
        }
    }

    internal static SceneProgram Read(BinaryReader reader)
    {
        var count = reader.ReadByte();
        if (count is 0 or > 64)
            throw new InvalidDataException("Invalid event script length.");
        var instructions = new SceneInstruction[count];
        for (var index = 0; index < count; index++)
        {
            var op = (SceneOp)reader.ReadByte();
            instructions[index] = op switch
            {
                SceneOp.AwaitSignal => new(op, Signal: (SceneSignal)reader.ReadByte()),
                SceneOp.AwaitOutside => new(op, Bounds: new(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte())),
                SceneOp.WaitFrames or SceneOp.ShowText or SceneOp.PublishMapAdvice or SceneOp.AwaitEnemyCount => new(op, Value: reader.ReadUInt16()),
                SceneOp.BranchOnEnemyCount => new(op, Value: reader.ReadByte(), Target: reader.ReadByte()),
                SceneOp.Jump => new(op, Target: reader.ReadByte()),
                SceneOp.End => new(op),
                _ => throw new InvalidDataException($"Unsupported event script opcode {(byte)op}."),
            };
        }
        return new SceneProgram(instructions);
    }
}

/// <summary>One event instance. Each blocking instruction yields to the gameplay update loop.</summary>
public sealed class SceneScript(SceneProgram program, Action<byte>? publishMapAdvice = null)
{
    private int _instruction;
    private int _elapsed;
    public ushort? Text { get; private set; }
    public bool Complete { get; private set; }

    public void Tick(SceneSignal signals, WalkingPosition position, int enemyCount = -1)
    {
        if (Complete || Text is not null)
            return;

        while (true)
        {
            var command = program[_instruction];
            switch (command.Op)
            {
                case SceneOp.PublishMapAdvice:
                    if (publishMapAdvice is null)
                        throw new InvalidOperationException("The event host does not support map advice.");
                    publishMapAdvice((byte)command.Value);
                    _instruction++;
                    continue;
                case SceneOp.BranchOnEnemyCount:
                    if (enemyCount == command.Value)
                    {
                        _instruction = command.Target;
                        return;
                    }
                    _instruction++;
                    continue;
                case SceneOp.Jump:
                    _instruction = command.Target;
                    break;
                case SceneOp.AwaitSignal when (signals & command.Signal) == command.Signal:
                case SceneOp.AwaitOutside when !command.Bounds.Contains(position):
                case SceneOp.AwaitEnemyCount when enemyCount == command.Value:
                case SceneOp.WaitFrames when ++_elapsed >= command.Value:
                    _instruction++;
                    _elapsed = 0;
                    break;
                case SceneOp.ShowText:
                    Text = command.Value;
                    _instruction++;
                    break;
                case SceneOp.End:
                    Complete = true;
                    break;
            }
            return;
        }
    }

    public void CloseText() => Text = null;
}

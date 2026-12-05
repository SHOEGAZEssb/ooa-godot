namespace Oracle.Core;

[Flags]
public enum SceneSignal : byte
{
    None = 0, EncounterFinished = 1, FirstActorLanded = 2, SecondActorLanded = 4,
    PlayerApproached = 8, BothActorsReady = 16, ChestOpened = 32, PushStarted = 64, PushLeft = 128,
}

public enum SceneOp : byte { AwaitSignal, AwaitOutside, WaitFrames, ShowText, End, ApplyEffect, BranchOnEnemyCount, Jump, AwaitEnemyCount, AwaitRoomFlags, WalkAxisPath, Yield, RequireSignal, AdvanceTreasureMotion, EndIfRoomFlags, ApplyRoomEffect, AwaitTriggerValue, AwaitLitTorches, BranchOnRoomFlags, PlayPresentation, BranchOnSignal, ShowChoice, BranchOnChoice, RunService, BranchOnCondition, AwaitDistinctSwordTiles }

public enum SceneEffect : byte
{
    SetPresentMapAdvice, SetPastMapAdvice, SetControlLock, RestoreActorMovement,
    StartRoomTileSequence, SetStoryFlag, AdvancePastStoryStage, PublishCue, SetTreasureVisible, GrantTreasure, StartTreasurePresentation, SetRoomFlag, RequestRoomWarp, BeginFollowing,
}

public enum RoomSceneEffect : byte
{
    // These values are written into imported scene packs; append new effects.
    SetCollisionRadii, SpawnTreasure, PlaySound, SpawnPuff, SetTile, IncrementState, OrRoomFlags,
    SetLayoutSwap, ClearLayoutSwap, SetControlLock, SetStoryFlag, ShakeScreenX, ShakeMagnitude, PlacePlayer, FacePlayer, LaunchLightning, StartBackgroundPalette, SetStagePose, ContinueStageAnimation, FadeStageToWhite, EnterRoom, GrantEquipment, SetSeason, StartStageAudio, FaceActor, ReleaseFollower, StartFieldTextbox,
}

public readonly record struct SceneBounds(byte Left, byte Top, byte Width, byte Height)
{
    internal bool IsValid => Width != 0 && Height != 0 && Left + Width <= 256 && Top + Height <= 256;

    internal bool Contains(WalkingPosition position)
        => unchecked((byte)((position.X >> 8) - Left)) < Width &&
           unchecked((byte)((position.Y >> 8) - Top)) < Height;
}

public readonly record struct SceneInstruction(SceneOp Op, SceneSignal Signal = SceneSignal.None,
    SceneBounds Bounds = default, ushort Value = 0, byte Target = 0, SceneEffect Effect = default, RoomSceneEffect RoomEffect = default);

/// <summary>Validated instructions separate from the systems that implement their effects.</summary>
public sealed class SceneProgram
{
    private const int MaximumInstructions = 96;
    private readonly SceneInstruction[] _instructions;
    internal SceneInstruction this[int index] => _instructions[index];
    public IEnumerable<ushort> TextIds => _instructions.Where(command => command.Op is SceneOp.ShowText or SceneOp.ShowChoice).Select(command => command.Value);

    internal bool IsImmediateConversation(ushort text)
        => _instructions.Length >= 2 && _instructions[^2] is { Op: SceneOp.ShowText } show && show.Value == text &&
            _instructions[..^2].All(command => command is { Op: SceneOp.ApplyEffect, Effect: SceneEffect.SetPresentMapAdvice });

    internal ushort? ImmediateGroundTreasure => _instructions is
        [{ Op: SceneOp.EndIfRoomFlags, Value: GroundTreasure.ItemObtained },
         { Op: SceneOp.ApplyRoomEffect, RoomEffect: RoomSceneEffect.SpawnTreasure } spawn,
         { Op: SceneOp.Yield }, { Op: SceneOp.End }] ? spawn.Value : null;

    internal bool ReadsSwordTerrain => _instructions.Any(step => step.Op == SceneOp.AwaitDistinctSwordTiles);

    internal bool ReadsRoomTriggers => _instructions.Any(step => step.Op == SceneOp.AwaitTriggerValue);

    internal byte? PersistentRoomTile(byte roomFlags)
    {
        if (_instructions[0] is not { Op: SceneOp.EndIfRoomFlags } guard || (roomFlags & guard.Value) == 0)
            return null;
        if (ReadsSwordTerrain)
        {
            // The collected-item flag, not the transient solve flag, restores this terrain.
            var replacement = _instructions.LastOrDefault(step => step.Op == SceneOp.ApplyRoomEffect && step.RoomEffect == RoomSceneEffect.SetTile);
            return replacement.Op == SceneOp.ApplyRoomEffect ? (byte)replacement.Value : null;
        }
        if (!_instructions.Any(step => step.Op == SceneOp.ApplyRoomEffect && step.RoomEffect == RoomSceneEffect.OrRoomFlags &&
                step.Value == guard.Value) ||
            _instructions[^2] is not { Op: SceneOp.ApplyRoomEffect, RoomEffect: RoomSceneEffect.SetTile } tile)
            return null;
        return (byte)tile.Value;
    }

    public SceneProgram(params SceneInstruction[] instructions)
    {
        if (instructions.Length is 0 or > MaximumInstructions || instructions[^1].Op != SceneOp.End ||
            instructions[..^1].Any(command => command.Op == SceneOp.End) || instructions.Any(command => !Valid(command, instructions.Length)))
            throw new InvalidDataException("Invalid event script program.");
        _instructions = [.. instructions];
    }

    private static bool Valid(SceneInstruction command, int length) => command.Op switch
    {
        SceneOp.AwaitSignal or SceneOp.RequireSignal => command.Signal != SceneSignal.None &&
            (command.Signal & ~(SceneSignal.EncounterFinished | SceneSignal.FirstActorLanded | SceneSignal.SecondActorLanded |
                SceneSignal.PlayerApproached | SceneSignal.BothActorsReady | SceneSignal.ChestOpened | SceneSignal.PushStarted | SceneSignal.PushLeft)) == 0,
        SceneOp.BranchOnSignal => command.Signal != SceneSignal.None && command.Target < length,
        SceneOp.AwaitOutside => command.Bounds.IsValid,
        SceneOp.WaitFrames or SceneOp.ShowText or SceneOp.ShowChoice => command.Value != 0,
        SceneOp.BranchOnChoice or SceneOp.BranchOnCondition => command.Value <= byte.MaxValue && command.Target < length,
        SceneOp.RunService => command.Value <= byte.MaxValue,
        SceneOp.AwaitEnemyCount or SceneOp.WalkAxisPath or SceneOp.AdvanceTreasureMotion or SceneOp.AwaitTriggerValue => command.Value <= byte.MaxValue,
        SceneOp.AwaitDistinctSwordTiles => command.Target is > 0 and <= 8 && (command.Value >> 8) != 0 && (byte)command.Value != 0,
        SceneOp.AwaitLitTorches => command.Value is > 0 and <= byte.MaxValue,
        SceneOp.AwaitRoomFlags or SceneOp.EndIfRoomFlags => command.Value is > 0 and <= byte.MaxValue,
        SceneOp.ApplyEffect => command.Effect switch
        {
            SceneEffect.SetPresentMapAdvice or SceneEffect.SetPastMapAdvice or SceneEffect.PublishCue => command.Value <= byte.MaxValue,
            SceneEffect.SetControlLock or SceneEffect.SetTreasureVisible => command.Value <= 1,
            SceneEffect.SetStoryFlag or SceneEffect.GrantTreasure or SceneEffect.SetRoomFlag => command.Value is > 0 and <= byte.MaxValue,
            SceneEffect.RestoreActorMovement or SceneEffect.StartRoomTileSequence or SceneEffect.AdvancePastStoryStage or SceneEffect.StartTreasurePresentation or SceneEffect.RequestRoomWarp or SceneEffect.BeginFollowing => command.Value == 0,
            _ => false,
        },
        SceneOp.ApplyRoomEffect => command.RoomEffect switch
        {
            RoomSceneEffect.SetCollisionRadii or RoomSceneEffect.SpawnTreasure => command.Value != 0,
            RoomSceneEffect.PlaySound or RoomSceneEffect.SetTile or RoomSceneEffect.ShakeScreenX => command.Value <= byte.MaxValue,
            RoomSceneEffect.ShakeMagnitude => command.Value <= 2,
            RoomSceneEffect.PlacePlayer => (command.Value >> 8) < 160 && (command.Value & 255) < 128,
            RoomSceneEffect.FacePlayer or RoomSceneEffect.FaceActor => command.Value <= 3,
            RoomSceneEffect.EnterRoom => command.Value < 0x0800,
            RoomSceneEffect.SetSeason => command.Value <= (byte)Season.Winter,
            RoomSceneEffect.GrantEquipment => ItemInventory.Supports((InventoryItem)(command.Value >> 8)) && (byte)command.Value != 0,
            RoomSceneEffect.LaunchLightning => command.Value <= byte.MaxValue,
            RoomSceneEffect.StartStageAudio => command.Value < 16,
            RoomSceneEffect.StartBackgroundPalette or RoomSceneEffect.ContinueStageAnimation or RoomSceneEffect.ReleaseFollower => command.Value == 0,
            RoomSceneEffect.SetStagePose or RoomSceneEffect.StartFieldTextbox => command.Value <= byte.MaxValue,
            RoomSceneEffect.FadeStageToWhite => command.Value is > 0 and <= byte.MaxValue,
            RoomSceneEffect.SetControlLock => command.Value <= 1,
            RoomSceneEffect.OrRoomFlags or RoomSceneEffect.SetStoryFlag => command.Value is > 0 and <= byte.MaxValue,
            RoomSceneEffect.SetLayoutSwap or RoomSceneEffect.ClearLayoutSwap => command.Value < 0x0200,
            RoomSceneEffect.SpawnPuff => command.Value <= 1,
            RoomSceneEffect.IncrementState => command.Value == 0,
            _ => false,
        },
        SceneOp.BranchOnRoomFlags => command.Value is > 0 and <= byte.MaxValue && command.Target < length,
        SceneOp.BranchOnEnemyCount => command.Value <= byte.MaxValue && command.Target < length,
        SceneOp.Jump => command.Target < length,
        SceneOp.End or SceneOp.Yield => true,
        SceneOp.PlayPresentation => command.Value <= byte.MaxValue,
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
                case SceneOp.AwaitSignal or SceneOp.RequireSignal:
                    writer.Write((byte)instruction.Signal);
                    break;
                case SceneOp.BranchOnSignal:
                    writer.Write((byte)instruction.Signal);
                    writer.Write(instruction.Target);
                    break;
                case SceneOp.AwaitOutside:
                    var bounds = instruction.Bounds;
                    writer.Write(new[] { bounds.Left, bounds.Top, bounds.Width, bounds.Height });
                    break;
                case SceneOp.WaitFrames or SceneOp.ShowText or SceneOp.ShowChoice or SceneOp.RunService or SceneOp.AwaitEnemyCount or SceneOp.AwaitRoomFlags or SceneOp.EndIfRoomFlags or SceneOp.WalkAxisPath or SceneOp.AdvanceTreasureMotion or SceneOp.AwaitTriggerValue or SceneOp.AwaitLitTorches or SceneOp.PlayPresentation:
                    writer.Write(instruction.Value);
                    break;
                case SceneOp.AwaitDistinctSwordTiles:
                    writer.Write(instruction.Value);
                    writer.Write(instruction.Target);
                    break;
                case SceneOp.ApplyEffect:
                    writer.Write((byte)instruction.Effect);
                    writer.Write((byte)instruction.Value);
                    break;
                case SceneOp.ApplyRoomEffect:
                    writer.Write((byte)instruction.RoomEffect);
                    writer.Write(instruction.Value);
                    break;
                case SceneOp.BranchOnEnemyCount or SceneOp.BranchOnRoomFlags or SceneOp.BranchOnChoice or SceneOp.BranchOnCondition:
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
        try { return ReadInstructions(reader); }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated event script.", error);
        }
    }

    private static SceneProgram ReadInstructions(BinaryReader reader)
    {
        var count = reader.ReadByte();
        if (count is 0 or > MaximumInstructions)
            throw new InvalidDataException("Invalid event script length.");
        var instructions = new SceneInstruction[count];
        for (var index = 0; index < count; index++)
        {
            var op = (SceneOp)reader.ReadByte();
            instructions[index] = op switch
            {
                SceneOp.AwaitSignal or SceneOp.RequireSignal => new(op, Signal: (SceneSignal)reader.ReadByte()),
                SceneOp.BranchOnSignal => new(op, Signal: (SceneSignal)reader.ReadByte(), Target: reader.ReadByte()),
                SceneOp.AwaitOutside => new(op, Bounds: new(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte())),
                SceneOp.WaitFrames or SceneOp.ShowText or SceneOp.ShowChoice or SceneOp.RunService or SceneOp.AwaitEnemyCount or SceneOp.AwaitRoomFlags or SceneOp.EndIfRoomFlags or SceneOp.WalkAxisPath or SceneOp.AdvanceTreasureMotion or SceneOp.AwaitTriggerValue or SceneOp.AwaitLitTorches or SceneOp.PlayPresentation
                    => new(op, Value: reader.ReadUInt16()),
                SceneOp.AwaitDistinctSwordTiles => new(op, Value: reader.ReadUInt16(), Target: reader.ReadByte()),
                SceneOp.ApplyEffect => ReadEffect(reader),
                SceneOp.ApplyRoomEffect => ReadRoomEffect(reader),
                SceneOp.BranchOnEnemyCount or SceneOp.BranchOnRoomFlags or SceneOp.BranchOnChoice or SceneOp.BranchOnCondition => new(op, Value: reader.ReadByte(), Target: reader.ReadByte()),
                SceneOp.Jump => new(op, Target: reader.ReadByte()),
                SceneOp.End or SceneOp.Yield => new(op),
                _ => throw new InvalidDataException($"Unsupported event script opcode {(byte)op}."),
            };
        }
        return new SceneProgram(instructions);
    }

    private static SceneInstruction ReadRoomEffect(BinaryReader reader)
    {
        var effect = (RoomSceneEffect)reader.ReadByte();
        return new(SceneOp.ApplyRoomEffect, Value: reader.ReadUInt16(), RoomEffect: effect);
    }

    private static SceneInstruction ReadEffect(BinaryReader reader)
    {
        var effect = (SceneEffect)reader.ReadByte();
        return new(SceneOp.ApplyEffect, Value: reader.ReadByte(), Effect: effect);
    }
}

/// <summary>One event instance. Each blocking instruction yields to the gameplay update loop.</summary>
public sealed class SceneScript(SceneProgram program, Action<SceneEffect, byte>? applyEffect = null, Func<byte, bool>? advanceMotion = null,
    Action<RoomSceneEffect, ushort>? applyRoomEffect = null, Func<byte, bool>? playPresentation = null,
    Func<byte, bool>? runService = null, Func<byte, bool>? testCondition = null)
{
    private int _instruction;
    private int _elapsed;
    public ushort? Text { get; private set; }
    public ushort? Choice { get; private set; }
    private byte? _choice;
    private HashSet<byte>? _hitTiles;
    public bool Complete { get; private set; }

    public void Tick(SceneSignal signals, WalkingPosition position, int enemyCount = -1, byte roomFlags = 0, byte? activeTriggers = null, int? litTorches = null,
        SwordTerrainHit? terrainHit = null, bool swordSpinning = false)
    {
        if (Complete || Text is not null || Choice is not null)
            return;

        for (var budget = 96; budget > 0; budget--)
        {
            var command = program[_instruction];
            switch (command.Op)
            {
                case SceneOp.ApplyEffect:
                    if (applyEffect is null)
                        throw new InvalidOperationException("The event host does not support scene effects.");
                    applyEffect(command.Effect, (byte)command.Value);
                    _instruction++;
                    continue;
                case SceneOp.ApplyRoomEffect:
                    if (applyRoomEffect is null)
                        throw new InvalidOperationException("The event host does not support room effects.");
                    applyRoomEffect(command.RoomEffect, command.Value);
                    _instruction++;
                    continue;
                case SceneOp.EndIfRoomFlags:
                    if ((roomFlags & command.Value) != 0)
                    {
                        Complete = true;
                        return;
                    }
                    _instruction++;
                    continue;
                case SceneOp.BranchOnChoice:
                    _instruction = _choice == command.Value ? command.Target : _instruction + 1;
                    continue;
                case SceneOp.BranchOnCondition:
                    if (testCondition is null)
                        throw new InvalidOperationException("The event host does not support script conditions.");
                    _instruction = testCondition((byte)command.Value) ? command.Target : _instruction + 1;
                    continue;
                case SceneOp.RunService:
                    if (runService is null)
                        throw new InvalidOperationException("The event host does not support script services.");
                    if (!runService((byte)command.Value))
                        return;
                    _instruction++;
                    break;
                case SceneOp.BranchOnSignal:
                    _instruction = (signals & command.Signal) == command.Signal ? command.Target : _instruction + 1;
                    continue;
                case SceneOp.BranchOnRoomFlags:
                    _instruction = (roomFlags & command.Value) == command.Value ? command.Target : _instruction + 1;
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
                case SceneOp.AwaitDistinctSwordTiles:
                    if (!swordSpinning)
                        _hitTiles?.Clear();
                    else if (terrainHit is { } hit &&
                        (hit.Metatile == (byte)command.Value || hit.Metatile == (byte)(command.Value >> 8)))
                    {
                        (_hitTiles ??= []).Add(hit.Tile);
                        if (_hitTiles.Count >= command.Target)
                        {
                            _instruction++;
                            continue;
                        }
                    }
                    return;
                case SceneOp.RequireSignal when (signals & command.Signal) == command.Signal:
                case SceneOp.AwaitTriggerValue when activeTriggers == command.Value:
                case SceneOp.AwaitLitTorches when litTorches == command.Value:
                case SceneOp.PlayPresentation when PlayPresentation((byte)command.Value):
                    _instruction++;
                    continue;
                case SceneOp.AwaitSignal when (signals & command.Signal) == command.Signal:
                case SceneOp.AwaitOutside when !command.Bounds.Contains(position):
                case SceneOp.AwaitEnemyCount when enemyCount == command.Value:
                case SceneOp.AwaitRoomFlags when (roomFlags & command.Value) == command.Value:
                case SceneOp.WalkAxisPath when AdvanceMotion((byte)command.Value):
                case SceneOp.AdvanceTreasureMotion when AdvanceMotion((byte)command.Value):
                case SceneOp.Yield:
                case SceneOp.WaitFrames when ++_elapsed >= command.Value:
                    _instruction++;
                    _elapsed = 0;
                    break;
                case SceneOp.ShowChoice:
                    Choice = command.Value;
                    _choice = null;
                    _instruction++;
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

    private bool AdvanceMotion(byte index)
        => advanceMotion?.Invoke(index) ?? throw new InvalidOperationException("The event host does not support scripted motion.");

    private bool PlayPresentation(byte index)
        => playPresentation?.Invoke(index) ?? throw new InvalidOperationException("The event host does not support presentations.");

    public void CloseText() => Text = null;

    /// <summary>Resume the script after the current choice is resolved by the text host.</summary>
    public void Choose(byte option)
    {
        if (Choice is null)
            throw new InvalidOperationException("The script is not waiting for a choice.");
        Choice = null;
        _choice = option;
    }
}

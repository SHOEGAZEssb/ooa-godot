namespace Oracle.Core;

/// <summary>Native interaction table entry that selects one compiled room script.</summary>
public readonly record struct RoomScriptKey(byte Interaction, byte Subtype, byte Dungeon = 0xff);

/// <summary>A room program and the world conditions its host supplies.</summary>
public readonly record struct DungeonScriptDefinition(SceneProgram Program, SpinTilePattern? SpinPattern = null)
{
    public const byte SpinCondition = 0;

    internal bool IsValid
    {
        get
        {
            var conditions = Program.Instructions.Where(step => step.Op == SceneOp.AwaitCondition).ToArray();
            return SpinPattern is { IsValid: true }
                ? conditions is [{ Value: SpinCondition }]
                : SpinPattern is null && conditions.Length == 0;
        }
    }

    internal byte? PersistentTile(byte roomFlags)
    {
        var steps = Program.Instructions;
        if (steps[0] is not { Op: SceneOp.EndIfRoomFlags } guard || (roomFlags & guard.Value) == 0)
            return null;

        var writesSolveFlag = steps.Any(step => step is { Op: SceneOp.ApplyRoomEffect, RoomEffect: RoomSceneEffect.OrRoomFlags } &&
            step.Value == guard.Value);
        // Spin puzzles restore their terrain by the collected-item flag, not the transient solve flag.
        var replacement = SpinPattern is not null ? steps.LastOrDefault(IsTileWrite) : steps[^2];
        return (SpinPattern is not null || writesSolveFlag) && IsTileWrite(replacement) ? (byte)replacement.Value : null;

        static bool IsTileWrite(SceneInstruction step) => step is { Op: SceneOp.ApplyRoomEffect, RoomEffect: RoomSceneEffect.SetTile };
    }
}

/// <summary>Compiled shared dungeon scripts indexed by their native interaction and subtype.</summary>
public sealed class DungeonScriptCatalog(Game game, IReadOnlyDictionary<RoomScriptKey, DungeonScriptDefinition> programs)
{
    private readonly Dictionary<RoomScriptKey, DungeonScriptDefinition> _programs = programs.ToDictionary();

    public bool Supports(RoomScriptKey key) => _programs.ContainsKey(key);

    /// <summary>Admit the supported dungeon producers in the room's native object order.</summary>
    public IEnumerable<DungeonScriptActor> Admit(IEnumerable<RoomObjectRecord> objects, byte dungeon = 0xff)
    {
        foreach (var record in objects)
            if (record.Kind == RoomObjectKind.PositionedInteraction &&
                _programs.TryGetValue(new(record.Id, record.Subtype, record.Id == 0x20 ? dungeon : (byte)0xff), out var program))
                yield return new(record.Id, record.Subtype, record.X, record.Y, program);
    }

    /// <summary>Bind the simple flag-guarded pickup producer to the common ground treasure actor.</summary>
    public ScriptedRupeePickup? RupeePickup(IEnumerable<RoomObjectRecord> objects, byte dungeon, RupeeTreasureCatalog treasures)
    {
        ScriptedRupeePickup? pickup = null;
        foreach (var actor in Admit(objects, dungeon))
        {
            if (actor.ImmediateGroundTreasure is not { } native ||
                treasures.Find((byte)(native >> 8), (byte)native) is not { IsScriptedGroundReward: true } item)
                continue;
            if (pickup is not null)
                return null; // multiple concurrent producers are not represented by one side room reward
            pickup = new(new((ushort)(actor.X << 8), (ushort)(actor.Y << 8)), item);
        }
        return pickup;
    }

    public void Write(Stream destination)
    {
        using var writer = new BinaryWriter(destination, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write("ORSC"u8);
        writer.Write((byte)5);
        writer.Write((byte)game);
        writer.Write(checked((byte)_programs.Count));
        foreach (var (key, program) in _programs.OrderBy(entry => entry.Key.Interaction).ThenBy(entry => entry.Key.Dungeon).ThenBy(entry => entry.Key.Subtype))
        {
            writer.Write(key.Interaction);
            writer.Write(key.Subtype);
            writer.Write(key.Dungeon);
            if (!program.IsValid)
                throw new InvalidDataException("A dungeon script has an invalid condition binding.");
            writer.Write(program.SpinPattern?.RequiredTiles ?? (byte)0);
            if (program.SpinPattern is { } pattern)
            {
                writer.Write(pattern.FirstMetatile);
                writer.Write(pattern.SecondMetatile);
            }
            program.Program.Write(writer);
        }
    }

    public static DungeonScriptCatalog Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        try
        {
            var header = reader.ReadBytes(4);
            var version = reader.ReadByte();
            if (!header.AsSpan().SequenceEqual("ORSC"u8) || version is not (1 or 2 or 3 or 4 or 5) || reader.ReadByte() != (byte)game)
                throw new InvalidDataException("Invalid shared dungeon script header.");
            var count = reader.ReadByte();
            if (count is 0 or > 64)
                throw new InvalidDataException("Invalid number of dungeon scripts.");
            var programs = new Dictionary<RoomScriptKey, DungeonScriptDefinition>();
            for (var index = 0; index < count; index++)
            {
                var interaction = version == 1 ? (byte)0x12 : reader.ReadByte();
                var subtype = reader.ReadByte();
                var dungeon = version >= 3 ? reader.ReadByte() : (byte)0xff;
                var required = version >= 5 ? reader.ReadByte() : (byte)0;
                SpinTilePattern? pattern = required == 0 ? null : new(reader.ReadByte(), reader.ReadByte(), required);
                var script = SceneProgram.Read(reader, version < 5 ? ReadLegacyCondition : null);
                var program = new DungeonScriptDefinition(script, pattern);
                if (!program.IsValid)
                    throw new InvalidDataException("A dungeon script has an invalid condition binding.");
                if (version == 2 && game == Game.Ages && interaction == 0x20 && subtype == 1)
                {
                    Add(new(interaction, subtype, 0), program);
                    Add(new(interaction, subtype, 13), program);
                }
                else
                    Add(new(interaction, subtype, dungeon), program);

                SceneInstruction? ReadLegacyCondition(byte opcode, BinaryReader payload)
                {
                    const byte legacySpinTileOpcode = 25;
                    if (opcode != legacySpinTileOpcode || pattern is not null)
                        return null;
                    pattern = new(payload.ReadByte(), payload.ReadByte(), payload.ReadByte());
                    return new(SceneOp.AwaitCondition, Value: DungeonScriptDefinition.SpinCondition);
                }
            }
            if (source.ReadByte() != -1)
                throw new InvalidDataException("Unexpected end of shared dungeon script data.");
            return new(game, programs);

            void Add(RoomScriptKey key, DungeonScriptDefinition program)
            {
                if (!programs.TryAdd(key, program))
                    throw new InvalidDataException("Duplicate shared dungeon script key.");
            }
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated shared dungeon script data.", error);
        }
    }
}

public readonly record struct DungeonScriptOutput(RoomSceneEffect Effect, ushort Value);

/// <summary>One native object running a shared room-scoped script.</summary>
public sealed class DungeonScriptActor
{
    private readonly SceneScript _script;
    private readonly DungeonScriptDefinition _definition;
    private readonly SpinTileGate? _spinGate;
    private bool _spinCondition;
    private readonly List<DungeonScriptOutput> _outputs = [];
    public byte Interaction { get; }
    public byte Subtype { get; }
    public byte X { get; }
    public byte Y { get; }
    public byte Tile => (byte)((Y & 0xf0) | X >> 4);
    public byte State { get; private set; }
    public byte RadiusY { get; private set; }
    public byte RadiusX { get; private set; }
    public bool Complete => _script.Complete;

    internal DungeonScriptActor(byte interaction, byte subtype, byte x, byte y, DungeonScriptDefinition definition)
    {
        Interaction = interaction;
        Subtype = subtype;
        X = x;
        Y = y;
        _definition = definition;
        _spinGate = definition.SpinPattern is { } pattern ? new(pattern) : null;
        _script = new(definition.Program, applyRoomEffect: ApplyEffect, testCondition: TestCondition);
    }

    internal ushort? ImmediateGroundTreasure => _definition.Program.ImmediateGroundTreasure;
    internal bool ReadsRoomTriggers => _definition.Program.ReadsRoomTriggers;
    internal byte? PersistentTile(byte roomFlags) => _definition.PersistentTile(roomFlags);

    /// <summary>Advance this object's script; an unknown enemy count cannot satisfy a clear check.</summary>
    public IReadOnlyList<DungeonScriptOutput> Tick(int? enemyCount, byte roomFlags, bool roomReady = true, bool scriptPaused = false, byte? activeTriggers = null, int? litTorches = null,
        SwordTerrainHit? terrainHit = null, bool swordSpinning = false)
    {
        _outputs.Clear();
        if (Complete || ((Interaction == 0x20 || Subtype == 1) && !roomReady))
            return _outputs;
        if (State == 0)
            State = 1;
        if (!scriptPaused)
        {
            _spinCondition = _spinGate?.Observe(terrainHit, swordSpinning) ?? false;
            _script.Tick(SceneSignal.None, default, enemyCount ?? -1, roomFlags, activeTriggers, litTorches);
        }
        if (Complete)
            (State, RadiusY, RadiusX) = (0, 0, 0);
        return _outputs;
    }

    private bool TestCondition(byte condition) => condition switch
    {
        DungeonScriptDefinition.SpinCondition when _spinGate is not null => _spinCondition,
        _ => throw new InvalidOperationException($"Unknown room script condition {condition}."),
    };

    private void ApplyEffect(RoomSceneEffect effect, ushort value)
    {
        switch (effect)
        {
            case RoomSceneEffect.SetCollisionRadii:
                (RadiusY, RadiusX) = ((byte)(value >> 8), (byte)value);
                break;
            case RoomSceneEffect.IncrementState:
                State++;
                break;
            default:
                _outputs.Add(new(effect, value));
                break;
        }
    }
}

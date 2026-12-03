namespace Oracle.Core;

/// <summary>Native interaction table entry that selects one compiled room script.</summary>
public readonly record struct RoomScriptKey(byte Interaction, byte Subtype);

/// <summary>Compiled shared dungeon scripts indexed by their native interaction and subtype.</summary>
public sealed class DungeonScriptCatalog(Game game, IReadOnlyDictionary<RoomScriptKey, SceneProgram> programs)
{
    private readonly Dictionary<RoomScriptKey, SceneProgram> _programs = programs.ToDictionary();

    public bool Supports(RoomScriptKey key) => _programs.ContainsKey(key);

    /// <summary>Admit the supported dungeon producers in the room's native object order.</summary>
    public IEnumerable<DungeonScriptActor> Admit(IEnumerable<RoomObjectRecord> objects)
    {
        foreach (var record in objects)
            if (record.Kind == RoomObjectKind.PositionedInteraction &&
                _programs.TryGetValue(new(record.Id, record.Subtype), out var program))
                yield return new(record.Id, record.Subtype, record.X, record.Y, program);
    }

    public void Write(Stream destination)
    {
        using var writer = new BinaryWriter(destination, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write("ORSC"u8);
        writer.Write((byte)2);
        writer.Write((byte)game);
        writer.Write(checked((byte)_programs.Count));
        foreach (var (key, program) in _programs.OrderBy(entry => entry.Key.Interaction).ThenBy(entry => entry.Key.Subtype))
        {
            writer.Write(key.Interaction);
            writer.Write(key.Subtype);
            program.Write(writer);
        }
    }

    public static DungeonScriptCatalog Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        try
        {
            var header = reader.ReadBytes(4);
            var version = reader.ReadByte();
            if (!header.AsSpan().SequenceEqual("ORSC"u8) || version is not (1 or 2) || reader.ReadByte() != (byte)game)
                throw new InvalidDataException("Invalid shared dungeon script header.");
            var count = reader.ReadByte();
            if (count is 0 or > 16)
                throw new InvalidDataException("Invalid number of dungeon scripts.");
            var programs = new Dictionary<RoomScriptKey, SceneProgram>();
            for (var index = 0; index < count; index++)
            {
                var interaction = version == 1 ? (byte)0x12 : reader.ReadByte();
                if (!programs.TryAdd(new(interaction, reader.ReadByte()), SceneProgram.Read(reader)))
                    throw new InvalidDataException("Duplicate shared dungeon script key.");
            }
            if (source.ReadByte() != -1)
                throw new InvalidDataException("Unexpected end of shared dungeon script data.");
            return new(game, programs);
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
    private readonly SceneProgram _program;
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

    internal DungeonScriptActor(byte interaction, byte subtype, byte x, byte y, SceneProgram program)
    {
        Interaction = interaction;
        Subtype = subtype;
        X = x;
        Y = y;
        _program = program;
        _script = new(program, applyRoomEffect: ApplyEffect);
    }

    internal byte? PersistentTile(byte roomFlags) => _program.PersistentRoomTile(roomFlags);

    /// <summary>Advance this object's script; an unknown enemy count cannot satisfy a clear check.</summary>
    public IReadOnlyList<DungeonScriptOutput> Tick(int? enemyCount, byte roomFlags, bool roomReady = true, bool scriptPaused = false)
    {
        _outputs.Clear();
        if (Complete || ((Interaction == 0x20 || Subtype == 1) && !roomReady))
            return _outputs;
        if (State == 0)
            State = 1;
        if (!scriptPaused)
            _script.Tick(SceneSignal.None, default, enemyCount ?? -1, roomFlags);
        if (Complete)
            (State, RadiusY, RadiusX) = (0, 0, 0);
        return _outputs;
    }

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

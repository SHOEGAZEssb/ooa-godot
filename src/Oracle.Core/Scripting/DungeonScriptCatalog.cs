namespace Oracle.Core;

/// <summary>Compiled shared dungeon scripts indexed by their native interaction subtype.</summary>
public sealed class DungeonScriptCatalog(Game game, IReadOnlyDictionary<byte, SceneProgram> programs)
{
    private readonly Dictionary<byte, SceneProgram> _programs = programs.ToDictionary();

    /// <summary>Admit the supported dungeon producers in the room's native object order.</summary>
    public IEnumerable<DungeonScriptActor> Admit(IEnumerable<RoomObjectRecord> objects)
    {
        foreach (var record in objects)
            if (record.Kind == RoomObjectKind.PositionedInteraction && record.Id == 0x12 &&
                _programs.TryGetValue(record.Subtype, out var program))
                yield return new(record.Subtype, record.X, record.Y, program);
    }

    public void Write(Stream destination)
    {
        using var writer = new BinaryWriter(destination, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write("ORSC"u8);
        writer.Write((byte)1);
        writer.Write((byte)game);
        writer.Write(checked((byte)_programs.Count));
        foreach (var (subtype, program) in _programs.OrderBy(entry => entry.Key))
        {
            writer.Write(subtype);
            program.Write(writer);
        }
    }

    public static DungeonScriptCatalog Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        try
        {
            if (!reader.ReadBytes(4).AsSpan().SequenceEqual("ORSC"u8) || reader.ReadByte() != 1 || reader.ReadByte() != (byte)game)
                throw new InvalidDataException("Invalid shared dungeon script header.");
            var count = reader.ReadByte();
            if (count is 0 or > 16)
                throw new InvalidDataException("Invalid number of dungeon scripts.");
            var programs = new Dictionary<byte, SceneProgram>();
            for (var index = 0; index < count; index++)
                if (!programs.TryAdd(reader.ReadByte(), SceneProgram.Read(reader)))
                    throw new InvalidDataException("Duplicate shared dungeon script subtype.");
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
    private readonly List<DungeonScriptOutput> _outputs = [];
    public byte Subtype { get; }
    public byte X { get; }
    public byte Y { get; }
    public byte Tile => (byte)((Y & 0xf0) | X >> 4);
    public byte State { get; private set; }
    public byte RadiusY { get; private set; }
    public byte RadiusX { get; private set; }
    public bool Complete => _script.Complete;

    internal DungeonScriptActor(byte subtype, byte x, byte y, SceneProgram program)
    {
        Subtype = subtype;
        X = x;
        Y = y;
        _script = new(program, applyRoomEffect: ApplyEffect);
    }

    /// <summary>Advance this object's script; an unknown enemy count cannot satisfy a clear check.</summary>
    public IReadOnlyList<DungeonScriptOutput> Tick(int? enemyCount, byte roomFlags, bool roomReady = true, bool scriptPaused = false)
    {
        _outputs.Clear();
        if (Complete || (Subtype == 1 && !roomReady))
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

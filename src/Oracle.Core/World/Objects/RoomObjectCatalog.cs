namespace Oracle.Core;

public enum RoomObjectKind : byte
{
    Interaction, PositionedInteraction, RandomEnemy, FixedEnemy, TilePart,
    ParameterizedInteraction, ParameterizedEnemy, ParameterizedPart, ItemDrop,
}

public enum RoomObjectEvent : byte { Any, Before, After }

/// <summary>One object in source order. Tile parts and item drops also keep the original short position in Parameter.</summary>
public readonly record struct RoomObjectRecord(RoomObjectKind Kind, byte Id, byte Subtype, byte Y, byte X,
    byte Flags, byte Parameter, byte Modes, RoomObjectEvent Event, bool FromPointer)
{
    public PositionedEnemyPlacement FixedEnemyIn(byte room)
        => Kind == RoomObjectKind.FixedEnemy ? new(room, Flags, Id, Subtype, Y, X)
            : throw new InvalidOperationException("The object is not a fixed enemy.");
}

/// <summary>Ordered object streams for the eight logical room groups of either Oracle game.</summary>
public sealed class RoomObjectCatalog
{
    public const int RoomCount = 8 * 256;
    private readonly RoomObjectRecord[][] _rooms;

    public RoomObjectCatalog(Game game, IEnumerable<RoomObjectRecord[]> rooms)
    {
        Game = game;
        _rooms = rooms.Select(room => room.ToArray()).ToArray();
        if (_rooms.Length != RoomCount)
            throw new InvalidDataException("A room object catalog must cover all logical groups.");
    }

    public Game Game { get; }

    /// <summary>List all possible records before evaluating the room's state.</summary>
    public ReadOnlySpan<RoomObjectRecord> Records(byte group, byte room)
        => group < 8 ? _rooms[(group << 8) | room] : throw new ArgumentOutOfRangeException(nameof(group));

    /// <summary>Select records for an ordinary room load, preserving their source order.</summary>
    public IEnumerable<RoomObjectRecord> Select(byte group, byte room, byte mode = 0, bool afterEvent = false, bool includePointers = true)
    {
        if (group >= 8 || mode >= 8)
            throw new ArgumentOutOfRangeException(group >= 8 ? nameof(group) : nameof(mode));
        var activeEvent = afterEvent ? RoomObjectEvent.After : RoomObjectEvent.Before;
        return _rooms[(group << 8) | room].Where(row => (row.Modes & (1 << mode)) != 0 &&
            (row.Event == RoomObjectEvent.Any || row.Event == activeEvent) && (includePointers || !row.FromPointer));
    }

    /// <summary>Spinner objects store a short tile position and color mask instead of ordinary coordinates.</summary>
    public IEnumerable<DungeonSpinnerPlacement> SpinnersIn(LayoutAddress address, byte mode = 0)
        => Select(address.Group, address.Index, mode).Where(row =>
            row is { Kind: RoomObjectKind.PositionedInteraction, Id: 0x7d, Subtype: <= 1, Y: < 0xb0, X: > 0 } &&
            (row.Y & 15) < 15).Select(row => new DungeonSpinnerPlacement(row.Y, row.X));

    /// <summary>Resolve the native one-time heart-piece producer in an Oracle room.</summary>
    public GroundTreasurePlacement? FixedHeartPiece(LayoutAddress address, byte mode = 0, bool afterEvent = false)
    {
        var (producer, subtype) = Game == Game.Ages ? (0xdc, 7) : (0x6b, 0x0a);
        GroundTreasurePlacement? pickup = null;
        foreach (var actor in Select(address.Group, address.Index, mode, afterEvent))
        {
            if (actor.Kind != RoomObjectKind.PositionedInteraction || actor.Id != producer || actor.Subtype != subtype)
                continue;
            // Do not race multiple producers against the same room item flag.
            if (pickup is not null)
                return null;
            pickup = new(address.Group, address.Index, actor.Y, actor.X, 0x2b, 0);
        }
        return pickup;
    }

    /// <summary>Return native random spawn groups in resolved room-object order.</summary>
    public IEnumerable<RandomEnemyRule> RandomEnemyGroups(LayoutAddress address, byte mode = 0, bool afterEvent = false)
        => Select(address.Group, address.Index, mode, afterEvent)
            .Where(record => record.Kind == RoomObjectKind.RandomEnemy)
            .Select(record => new RandomEnemyRule(address.Index, record.Flags, record.Id, record.Subtype));

    /// <summary>Return ordinary fixed placements of a given native enemy type.</summary>
    public IEnumerable<PositionedEnemyPlacement> FixedEnemies(byte group, byte room, byte enemy, byte subtype,
        byte mode = 0, bool afterEvent = false)
        => Select(group, room, mode, afterEvent)
            .Where(record => record.Kind == RoomObjectKind.FixedEnemy && record.Id == enemy && record.Subtype == subtype)
            .Select(record => record.FixedEnemyIn(room));

    /// <summary>Find floor blocks controlled by a native pseudo-enemy trigger.</summary>
    public IEnumerable<BlockGatePlacement> BlockGatesIn(LayoutAddress room, byte mode = 0)
        => Select(room.Group, room.Index, mode)
            .Where(IsBlockTrigger)
            .Select(record => new BlockGatePlacement(room.Index, (byte)((record.Y & 0xf0) | (record.X >> 4)), record.Subtype));

    /// <summary>Bind one native trigger and preserve its order relative to supported consumers.</summary>
    public FloorBlockTriggerBinding? InitialFloorBlockTrigger(LayoutAddress room, RoomLayout layout, byte mode = 0,
        DungeonScriptCatalog? scripts = null, byte dungeon = 0xff)
    {
        if (Game != Game.Ages || room.Group is not (4 or 5) || !layout.IsLarge)
            return null;
        var records = Select(room.Group, room.Index, mode).ToArray();
        var triggerIndex = Array.FindIndex(records, IsBlockTrigger);
        var firstShutter = Array.FindIndex(records, IsEnemyShutter);
        var lastShutter = Array.FindLastIndex(records, IsEnemyShutter);
        var stairIndex = scripts?.Supports(new(0x20, 1, dungeon)) == true ? Array.FindIndex(records, row => row is
            { Kind: RoomObjectKind.PositionedInteraction, Id: 0x20, Subtype: 1 }) : -1;
        if (triggerIndex < 0 || firstShutter < 0 && stairIndex <= triggerIndex ||
            firstShutter >= 0 && firstShutter < triggerIndex && lastShutter > triggerIndex ||
            stairIndex >= 0 && stairIndex < triggerIndex || records.Count(IsBlockTrigger) != 1)
            return null;

        var trigger = records[triggerIndex];
        var x = trigger.X >> 4;
        var y = trigger.Y >> 4;
        return trigger.Subtype == 1 && x < layout.Width && y < layout.Height
            ? new(new(room.Index, (byte)(y * layout.Stride + x), trigger.Subtype), layout.TileAt(x, y),
                firstShutter >= 0 ? FloorBlockTriggerTarget.EnemyShutter : FloorBlockTriggerTarget.RoomScript,
                AfterShutters: lastShutter >= 0 && lastShutter < triggerIndex)
            : null;
    }

    /// <summary>Resolve the unique native trigger and persistent stair-writing script for a room visit.</summary>
    public BlockStairAdmission? BlockStairIn(LayoutAddress room, RoomLayout layout, DungeonScriptCatalog scripts,
        byte dungeon, byte mode = 0)
    {
        if (InitialFloorBlockTrigger(room, layout, mode, scripts, dungeon) is not
            { Target: FloorBlockTriggerTarget.RoomScript } trigger)
            return null;
        var stairs = scripts.Admit(Select(room.Group, room.Index, mode), dungeon)
            .Where(actor => actor is { Interaction: 0x20, Subtype: 1 })
            .Take(2).ToArray();
        if (stairs is not [var stair] || stair.PersistentTile(0x80) is not byte revealed ||
            stair.X >> 4 >= layout.Width || stair.Y >> 4 >= layout.Height)
            return null;
        return new(new(room.Index, trigger.Placement.Tile, stair.Tile, revealed), stair, trigger);
    }

    private static bool IsEnemyShutter(RoomObjectRecord record)
        => record is { Kind: RoomObjectKind.PositionedInteraction, Id: 0x1e, Subtype: >= 8 and <= 11, X: 0, Y: < 0xb0 };

    private static bool IsBlockTrigger(RoomObjectRecord record)
        => record is { Kind: RoomObjectKind.PositionedInteraction, Id: 0x13 };

    public void Write(Stream destination)
    {
        using var writer = new BinaryWriter(destination, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write("OROB"u8);
        writer.Write((byte)1);
        writer.Write((byte)Game);
        foreach (var room in _rooms)
        {
            writer.Write(checked((ushort)room.Length));
            foreach (var row in room)
            {
                writer.Write((byte)row.Kind);
                writer.Write(row.Id);
                writer.Write(row.Subtype);
                writer.Write(row.Y);
                writer.Write(row.X);
                writer.Write(row.Flags);
                writer.Write(row.Parameter);
                writer.Write(row.Modes);
                writer.Write((byte)row.Event);
                writer.Write(row.FromPointer);
            }
        }
    }

    public static RoomObjectCatalog Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        try
        {
            if (!reader.ReadBytes(4).AsSpan().SequenceEqual("OROB"u8) || reader.ReadByte() != 1 || reader.ReadByte() != (byte)game)
                throw new InvalidDataException("Invalid room object catalog header.");
            var rooms = new RoomObjectRecord[RoomCount][];
            for (var index = 0; index < rooms.Length; index++)
            {
                var count = reader.ReadUInt16();
                if (count > 256)
                    throw new InvalidDataException("Room object record count is out of range.");
                var rows = new RoomObjectRecord[count];
                for (var i = 0; i < count; i++)
                {
                    var kind = (RoomObjectKind)reader.ReadByte();
                    var id = reader.ReadByte();
                    var subtype = reader.ReadByte();
                    var y = reader.ReadByte();
                    var x = reader.ReadByte();
                    var flags = reader.ReadByte();
                    var parameter = reader.ReadByte();
                    var modes = reader.ReadByte();
                    var state = (RoomObjectEvent)reader.ReadByte();
                    var pointer = reader.ReadByte();
                    if (kind > RoomObjectKind.ItemDrop || modes == 0 || state > RoomObjectEvent.After || pointer > 1)
                        throw new InvalidDataException("Invalid room object record.");
                    rows[i] = new(kind, id, subtype, y, x, flags, parameter, modes, state, pointer == 1);
                }
                rooms[index] = rows;
            }
            if (source.ReadByte() != -1)
                throw new InvalidDataException("Unexpected bytes after the room object catalog.");
            return new(game, rooms);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated room object catalog.", error);
        }
    }
}

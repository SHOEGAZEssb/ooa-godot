namespace Oracle.Core;

/// <summary>Original item-screen ring page, driven by native cursor transitions for each box level.</summary>
public sealed class RingEquipmentMenu(RingBox box, RingEquipmentRules rules)
{
    public byte Cursor { get; private set; }
    public bool IsOpen { get; private set; }
    public byte Level => box.Level;
    public byte? Active => box.Active;
    public ReadOnlySpan<byte> Slots => box.Slots;
    public byte? Hovered => Cursor >= 0x10 && Cursor - 0x10 < Slots.Length && Slots[Cursor - 0x10] < 64
        ? Slots[Cursor - 0x10] : null;
    public (int X, int Y) CursorPosition => rules.Position(Cursor);

    public void Open() => IsOpen = true;
    public void Close() => IsOpen = false;

    /// <summary>Apply a direction or native A selection. B is not an equipment command on this page.</summary>
    public void Tick(DPad directions, ItemButtons items, bool boxing = false)
    {
        if (!IsOpen)
            return;
        if ((items & ItemButtons.A) != 0)
        {
            if (!boxing)
                box.Toggle(Cursor - 0x10);
            return;
        }
        var flags = (byte)directions >> 4;
        for (var index = 0; index < 4; index++)
            if ((flags & (1 << index)) != 0)
            {
                Cursor = rules.Move(Level, Cursor, index);
                break;
            }
    }
}

/// <summary>Observed original secondary item-screen selection and cursor geometry.</summary>
public sealed class RingEquipmentRules
{
    private static readonly int[] Rows = [15, 17, 19, 21];
    private readonly byte[][] _movements;
    private readonly byte[] _positions;

    private RingEquipmentRules(byte[][] movements, byte[] positions)
        => (_movements, _positions) = (movements, positions);

    internal byte Move(byte level, byte cursor, int direction) => _movements[level][cursor * 4 + direction];

    internal (int X, int Y) Position(byte cursor)
    {
        var packed = _positions[cursor];
        return ((packed & 15) * 8, (packed >> 4) * 8);
    }

    public static RingEquipmentRules Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORER\x01"u8) || reader.ReadByte() != (byte)game)
            throw new InvalidDataException("Invalid Ring Box Item Screen rules.");
        var positions = reader.ReadBytes(21);
        var movements = Rows.Select(count => reader.ReadBytes(count * 4)).ToArray();
        if (positions.Length != 21 || movements.Where((row, level) =>
            row.Length != Rows[level] * 4 || row.Any(value => value >= Rows[level])).Any() || source.ReadByte() >= 0)
            throw new InvalidDataException("Truncated or invalid Ring Box Item Screen rules.");
        return new(movements, positions);
    }
}

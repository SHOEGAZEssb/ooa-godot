namespace Oracle.Core;

/// <summary>Original equipment screen cursor offsets in native button priority order.</summary>
public sealed class EquipmentMenuRules
{
    private readonly byte[] _values;
    private EquipmentMenuRules(byte[] values) => _values = values;
    internal int Capacity => _values[6];
    internal int Offset(int index) => (sbyte)_values[7 + index];

    public static EquipmentMenuRules Read(Stream source, Game game)
    {
        var data = new byte[11];
        source.ReadExactly(data);
        if (!data.AsSpan(0, 5).SequenceEqual("OREM\x01"u8) || data[5] != (byte)game ||
            data[6] != ItemInventory.StorageCapacity || data.AsSpan(7).Contains((byte)0) || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid equipment menu rules.");
        return new(data);
    }
}

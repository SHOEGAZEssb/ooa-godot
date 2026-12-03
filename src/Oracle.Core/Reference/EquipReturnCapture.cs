using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Native physical button input and Link state following a real first-sword award.</summary>
public sealed class EquipReturnCapture
{
    private const int Frames = 28;
    private const int RowBytes = 7;
    private readonly byte[] _bytes;
    private int _step;
    private EquipReturnCapture(byte[] bytes) => _bytes = bytes;

    public bool Complete => _step == Frames;
    public DPad Direction => (DPad)(_bytes[8 + _step * RowBytes] & 0xf0);
    public ItemButtons Buttons => (ItemButtons)(_bytes[8 + _step * RowBytes] & 3);

    public static EquipReturnCapture Read(Stream source)
    {
        var bytes = new byte[8 + Frames * RowBytes];
        source.ReadExactly(bytes);
        if (!bytes.AsSpan(0, 5).SequenceEqual("OREQ\x01"u8) || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid equipment trace.");
        return new EquipReturnCapture(bytes);
    }

    public void Verify(ItemInventory inventory, WalkingPosition position, int facing, bool swordActive)
    {
        var row = _bytes.AsSpan(8 + _step++ * RowBytes, RowBytes);
        var expected = new WalkingPosition(BinaryPrimitives.ReadUInt16LittleEndian(row[3..]), BinaryPrimitives.ReadUInt16LittleEndian(row[1..]));
        if ((byte)inventory.A != _bytes[5] || (byte)inventory.B != _bytes[6] || inventory.Level(InventoryItem.Sword) != _bytes[7] ||
            position != expected || facing != row[5] || swordActive != (row[6] != 0))
            throw new InvalidDataException($"Native equipped sword update {_step}: {position}/{expected}, facing {facing}/{row[5]}, sword {swordActive}/{row[6] != 0}.");
    }
}

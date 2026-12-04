namespace Oracle.Core;

/// <summary>Native amount, text, illustration and pickup behavior for one Rupee treasure variant.</summary>
public readonly record struct RupeeTreasure(ushort Amount, byte Text, byte Graphics, byte Presentation)
{
    public bool IsScriptedGroundReward => Presentation == 8 && Text != 0xff && Amount > 0;
}

public sealed class RupeeTreasureCatalog(IEnumerable<RupeeTreasure> variants)
{
    public const byte TreasureId = 0x28;
    private readonly RupeeTreasure[] _variants = variants.ToArray();

    public RupeeTreasure? Find(byte treasure, byte subtype)
        => treasure == TreasureId && subtype < _variants.Length ? _variants[subtype] : null;

    public void Write(Stream destination)
    {
        using var writer = new BinaryWriter(destination, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write("ORUR\x01"u8);
        writer.Write(checked((byte)_variants.Length));
        foreach (var row in _variants)
        {
            writer.Write(row.Amount);
            writer.Write(row.Text);
            writer.Write(row.Graphics);
            writer.Write(row.Presentation);
        }
    }

    public static RupeeTreasureCatalog Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        try
        {
            var header = reader.ReadBytes(5);
            var count = reader.ReadByte();
            if (!header.AsSpan().SequenceEqual("ORUR\x01"u8) || count is 0 or > 64)
                throw new InvalidDataException("Invalid Rupee treasure catalog.");
            var variants = new RupeeTreasure[count];
            for (var index = 0; index < count; index++)
            {
                variants[index] = new(reader.ReadUInt16(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte());
                if (variants[index].Amount > 999)
                    throw new InvalidDataException("Invalid native Rupee amount.");
            }
            if (source.ReadByte() != -1)
                throw new InvalidDataException("Unexpected bytes after the Rupee treasure catalog.");
            return new(variants);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated Rupee treasure catalog.", error);
        }
    }
}

/// <summary>Keep verified ground Rupee rewards in the same wallet throughout a room session.</summary>
public sealed class RupeeWallet
{
    public int Balance { get; private set; }
    internal void Load(int balance)
    {
        if (balance is < 0 or > 999)
            throw new ArgumentOutOfRangeException(nameof(balance));
        Balance = balance;
    }

    internal void Credit(ushort amount) => Balance = Math.Min(999, Balance + amount);
    internal bool TrySpend(ushort amount)
    {
        if (Balance < amount)
            return false;
        Balance -= amount;
        return true;
    }
}

/// <summary>One native room script's supported immediate treasure placement.</summary>
public readonly record struct ScriptedRupeePickup(WalkingPosition Position, RupeeTreasure Treasure);

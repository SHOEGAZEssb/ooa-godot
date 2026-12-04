namespace Oracle.Core;

/// <summary>Passive quest items supported by the room engine, identified by native treasure IDs.</summary>
public enum QuestTreasure : byte { MastersPlaque = 0x54 }

/// <summary>Progression carried between rooms independently of Link's button inventory.</summary>
internal readonly record struct QuestProgress(byte Essences, byte TreasureBits)
{
    internal const byte ValidTreasures = 1;

    public bool Contains(QuestTreasure treasure) => (TreasureBits & Bit(treasure)) != 0;

    public QuestProgress Grant(QuestTreasure treasure) => this with { TreasureBits = (byte)(TreasureBits | Bit(treasure)) };

    private static byte Bit(QuestTreasure treasure) => treasure switch
    {
        QuestTreasure.MastersPlaque => 1,
        _ => throw new ArgumentOutOfRangeException(nameof(treasure)),
    };
}

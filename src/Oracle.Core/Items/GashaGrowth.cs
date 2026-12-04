namespace Oracle.Core;

/// <summary>Planted plots and the global enemy defeats counted by each plot.</summary>
internal sealed class GashaGrowth
{
    internal const int SpotCount = 16;
    private readonly byte[] _kills = new byte[SpotCount];

    internal ushort Planted { get; private set; }
    internal ushort Maturity { get; private set; }
    internal bool HeartAwarded { get; private set; }
    internal void Mature(int value) => Maturity = (ushort)Math.Clamp(Maturity + value, 0, ushort.MaxValue);
    internal void AwardHeart() => HeartAwarded = true;

    internal void RestoreRewardState(ushort maturity, bool heartAwarded)
        => (Maturity, HeartAwarded) = (maturity, heartAwarded);
    internal bool IsPlanted(byte id) => (Planted & (1 << id)) != 0;
    internal bool ReachedThreshold(byte id, byte requiredKills) => IsPlanted(id) && _kills[id] >= requiredKills;

    internal void Plant(byte id)
    {
        Planted |= (ushort)(1 << id);
        _kills[id] = 0;
    }

    internal void Clear(byte id) => Planted &= (ushort)~(1 << id);

    internal void CountEnemyDefeat()
    {
        Mature(3);
        for (var id = 0; id < _kills.Length; id++)
            if (_kills[id] < byte.MaxValue)
                _kills[id]++;
    }

    internal byte[] Snapshot() => (byte[])_kills.Clone();

    internal void Restore(ushort planted, ReadOnlySpan<byte> kills)
    {
        if (kills.Length != SpotCount)
            throw new InvalidDataException("Invalid Gasha kill counters.");
        Planted = planted;
        kills.CopyTo(_kills);
    }
}

/// <summary>The native room-loader substitution for a planted Gasha plot.</summary>
public sealed class GashaGrowthRules
{
    private readonly byte[] _tree;

    private GashaGrowthRules(byte kills, byte soil, byte[] tree, GashaNutRule? nut)
        => (RequiredKills, EmptySoil, _tree, Nut) = (kills, soil, tree, nut);

    internal byte RequiredKills { get; }
    internal byte EmptySoil { get; }
    internal GashaNutRule? Nut { get; }

    internal void PlaceTree(RoomTileState tiles, int soil)
    {
        var topLeft = soil - 16;
        for (var i = 0; i < 4; i++)
            tiles.Replace(topLeft + (i / 2) * 16 + i % 2, _tree[2 * i], _tree[2 * i + 1]);
    }

    public static GashaGrowthRules Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        var signature = reader.ReadBytes(4);
        var version = reader.ReadByte();
        if (!signature.AsSpan().SequenceEqual("ORGG"u8) || version is not (1 or 2) || reader.ReadByte() != (byte)game)
            throw new InvalidDataException("Invalid Gasha growth rules.");
        var threshold = reader.ReadByte();
        var soil = reader.ReadByte();
        var tree = reader.ReadBytes(8);
        GashaNutRule? nut = version == 2 ? new GashaNutRule(reader.ReadByte(), reader.ReadSByte(), reader.ReadSByte()) : null;
        if (threshold == 0 || tree.Length != 8 || nut is { } ripe &&
            (ripe.RequiredKills <= threshold || Math.Abs((int)ripe.OffsetX) >= 16 || Math.Abs((int)ripe.OffsetY) >= 16) ||
            source.ReadByte() != -1)
            throw new InvalidDataException("Invalid Gasha growth or ripening data.");
        return new(threshold, soil, tree, nut);
    }
}


internal readonly record struct GashaNutRule(byte RequiredKills, sbyte OffsetX, sbyte OffsetY);

/// <summary>A ripe nut hanging at its native offset from a Gasha plot.</summary>
public readonly record struct GashaNut(byte Plot, WalkingPosition Position)
{
    internal int PartSlot { get; init; }
}

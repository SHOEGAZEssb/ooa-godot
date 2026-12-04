namespace Oracle.Core;

/// <summary>Planted plots and the global enemy defeats counted by each plot.</summary>
internal sealed class GashaGrowth
{
    internal const int SpotCount = 16;
    private readonly byte[] _kills = new byte[SpotCount];

    internal ushort Planted { get; private set; }
    internal bool IsPlanted(byte id) => (Planted & (1 << id)) != 0;
    internal bool HasTree(byte id, byte requiredKills) => IsPlanted(id) && _kills[id] >= requiredKills;

    internal void Plant(byte id)
    {
        Planted |= (ushort)(1 << id);
        _kills[id] = 0;
    }

    internal void CountEnemyDefeat()
    {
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

    private GashaGrowthRules(byte kills, byte soil, byte[] tree) => (RequiredKills, EmptySoil, _tree) = (kills, soil, tree);

    internal byte RequiredKills { get; }
    internal byte EmptySoil { get; }

    internal void PlaceTree(RoomTileState tiles, int soil)
    {
        var topLeft = soil - 16;
        for (var i = 0; i < 4; i++)
            tiles.Replace(topLeft + (i / 2) * 16 + i % 2, _tree[2 * i], _tree[2 * i + 1]);
    }

    public static GashaGrowthRules Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORGG\x01"u8) || reader.ReadByte() != (byte)game)
            throw new InvalidDataException("Invalid Gasha growth rules.");
        var threshold = reader.ReadByte();
        var soil = reader.ReadByte();
        var tree = reader.ReadBytes(8);
        if (threshold == 0 || tree.Length != 8 || source.ReadByte() != -1)
            throw new InvalidDataException("Incomplete Gasha room substitution.");
        return new(threshold, soil, tree);
    }
}

namespace Oracle.Core;

/// <summary>The native two-byte random stream, including the values used by actor logic.</summary>
public sealed class OracleRandom(ushort seed)
{
    public ushort State { get; private set; } = seed;

    public (int Output, int High, int Low) Next()
    {
        var triple = unchecked((ushort)(State * 3));
        var high = triple >> 8;
        var output = (high + (State & 255)) & 255;
        State = (ushort)((high << 8) | output);
        return (output, high, triple & 255);
    }

    /// <summary>Make the room's deterministic permutation without further RNG draws during placement.</summary>
    internal byte[] ShuffleTiles()
    {
        var tiles = new byte[256];
        for (var index = 0; index < tiles.Length; index++)
            tiles[index] = (byte)index;

        Swap(255, Next().Output);
        for (var index = 255; index != 0; index--)
            Swap(index, Next().Output * index >> 8);
        return tiles;

        void Swap(int first, int second)
            => (tiles[first], tiles[second]) = (tiles[second], tiles[first]);
    }
}

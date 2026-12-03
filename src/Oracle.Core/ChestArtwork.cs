namespace Oracle.Core;

/// <summary>Native open chest metatile and the treasure's transparent OAM pixels.</summary>
public sealed record ChestArtwork(byte[] OpenTile, byte[] Treasure)
{
    public const int TileSize = 16;
    public const int ActorSize = 24;

    public static ChestArtwork Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORCT\x01"u8))
            throw new InvalidDataException("Invalid chest artwork header.");
        var tile = reader.ReadBytes(TileSize * TileSize * 3);
        var treasure = reader.ReadBytes(ActorSize * ActorSize * 4);
        if (tile.Length != TileSize * TileSize * 3 || treasure.Length != ActorSize * ActorSize * 4 ||
            source.ReadByte() != -1)
            throw new InvalidDataException("Invalid chest artwork size.");
        return new ChestArtwork(tile, treasure);
    }
}

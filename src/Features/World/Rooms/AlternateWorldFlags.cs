namespace Oracles;

// bank2.updateTilesetFlagsForIndoorRoomInAltWorld shares bit 7 between
// past Labrynna and Subrosia. Unmarked rooms retain their tileset flags.
internal sealed class AlternateWorldFlags(string assetRoot)
{
    private const int RoomsPerGroup = 256, GroupCount = 8, BytesPerGroup = RoomsPerGroup / 8;
    private readonly byte[] _rooms = OracleGraphicsData.ReadBytes(
        assetRoot + "metadata/rooms_in_alt_world.bin", GroupCount * BytesPerGroup);

    internal byte Apply(int group, int room, byte flags)
    {
        if (group != 0 && (_rooms[group * BytesPerGroup + room / 8] & (1 << (room & 7))) != 0)
            flags |= (byte)TilesetFlags.AlternateWorld;
        return flags;
    }
}

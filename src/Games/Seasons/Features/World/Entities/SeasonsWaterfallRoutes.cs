namespace Oracles;

internal readonly record struct SeasonsWaterfallRoute(byte DestinationGroup, byte DestinationRoom,
    byte DestinationPosition, byte RadiusY, byte RadiusX, bool IsExit);

// specialWarp.s dispatches $1f:$02-$04 to the entrance handler and $05-$07 to the exit handler.
internal static class SeasonsWaterfallRoutes
{
    private const int FirstEntrance = 0x02, FirstExit = 0x05, LastExit = 0x07;
    private const int OverworldGroup = 0, CaveGroup = 5;
    internal static readonly GeneratedTableSchema Schema = new("Seasons waterfall warps",
        GeneratedTableKeySemantics.Unique,
        ["subid", "dest-group", "dest-room", "position", "radius-y", "radius-x", "source"],
        ["subid"], headerRequired: true);

    internal static readonly IReadOnlyDictionary<int, SeasonsWaterfallRoute> BySubId = Parse(
        GeneratedTable.Load(SeasonsGameContent.AssetRoot + "objects/waterfall_warps.tsv", Schema));

    internal static IReadOnlyDictionary<int, SeasonsWaterfallRoute> Parse(GeneratedTable table)
    {
        var routes = new Dictionary<int, SeasonsWaterfallRoute>();
        foreach (var row in table.Rows)
        {
            int subId = row.HexByte(0);
            if (subId is < FirstEntrance or > LastExit || routes.ContainsKey(subId))
                throw row.Invalid(0, "a unique waterfall subid $1f:$02-$07");
            bool exit = subId >= FirstExit;
            byte group = (byte)row.HexByte(1);
            if (group != (exit ? OverworldGroup : CaveGroup))
                throw row.Invalid(1, exit ? "a waterfall exit to the overworld ($00)" : "a waterfall entrance to a cave ($05)");
            byte room = (byte)row.HexByte(2);
            byte position = (byte)row.HexByte(3);
            int width = exit ? OracleRoomData.ViewportWidth / OracleRoomData.MetatileSize : OracleRoomData.LargeRoomWidthInTiles;
            int height = exit ? OracleRoomData.ViewportHeight / OracleRoomData.MetatileSize : OracleRoomData.LargeRoomHeightInTiles;
            if ((position & 0x0f) >= width || (position >> 4) >= height)
                throw row.Invalid(3, $"a packed position inside waterfall destination ${group:x2}:${room:x2}");
            byte radiusY = (byte)row.Decimal(4, 1, byte.MaxValue);
            byte radiusX = (byte)row.Decimal(5, exit ? 0 : 1, exit ? 0 : byte.MaxValue);
            row.RequiredString(6);
            routes.Add(subId, new(group, room, position, radiusY, radiusX, exit));
        }
        for (int subId = FirstEntrance; subId <= LastExit; subId++)
            if (!routes.ContainsKey(subId))
                throw new InvalidOperationException($"{table.Path}: missing waterfall route $1f:${subId:x2}.");
        return routes;
    }
}

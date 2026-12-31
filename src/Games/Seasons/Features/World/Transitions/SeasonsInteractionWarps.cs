namespace Oracles;

// direct writes to wWarpDestVariables bypass the indexed tile and edge warp tables.
internal static class SeasonsInteractionWarps
{
    private const int DirectRoom = 0x80, KeepSeason = 0x40, GroupMask = 7, FadeRequest = 3;
    private static readonly Dictionary<(int Id, int SubId), GeneratedTableRow> Destinations = GeneratedTable.Load(
        SeasonsGameContent.AssetRoot + "objects/interaction_warps.tsv",
        new("Seasons interaction warps", GeneratedTableKeySemantics.Unique,
            ["id", "subid", "dest-group", "dest-room", "transition", "position", "warp-transition-2", "source", "dive-radius"],
            ["id", "subid"], headerRequired: true)).Rows.ToDictionary(row => (row.HexByte(0), row.HexByte(1)));

    internal static bool HasDestination(NativeObjectInstruction source) =>
        Destinations.ContainsKey((source.Id, source.SubId));

    internal static int DiveRadius(NativeObjectInstruction source) =>
        Destinations.TryGetValue((source.Id, source.SubId), out var row)
            ? row.Decimal(8, 1, 0x7f)
            : throw new InvalidOperationException($"{source.Source}: missing dive radius.");

    internal static Warp Create(NativeObjectInstruction source, OracleRoomData room, Vector2 position)
    {
        if (!Destinations.TryGetValue((source.Id, source.SubId), out var row))
            throw new InvalidOperationException($"{source.Source}: missing warp for ${source.Id:x2}:${source.SubId:x2}.");
        int group = row.HexByte(2), transition = row.HexByte(4);
        if ((group & ~(GroupMask | KeepSeason)) != DirectRoom)
            throw row.Invalid(2, "a direct wWarpDestGroup with a valid group");
        if (row.HexByte(6) != FadeRequest)
            throw row.Invalid(6, "wWarpTransition2=$03 for a direct fade");

        // $03 requests the fade directly, bypassing Link's source transition handler.
        return new(room.Group, room.Id, room.GetPackedPosition(position), 0, WarpSourceTransition.FadeOut,
            group & GroupMask, row.HexByte(3), row.HexByte(5), transition >> 4, transition & 0x0f,
            DirectFadeOut: true, PreserveDestinationSeason: (group & KeepSeason) != 0, NativeSource: row.RequiredString(7));
    }
}

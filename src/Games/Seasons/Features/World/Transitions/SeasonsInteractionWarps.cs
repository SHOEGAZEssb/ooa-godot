namespace Oracles;

// direct writes to wWarpDestVariables bypass the indexed tile and edge warp tables.
internal static class SeasonsInteractionWarps
{
    private const int DirectRoom = 0x80, KeepSeason = 0x40, GroupMask = 7, FadeRequest = 3;
    private static readonly GeneratedTable Destinations = GeneratedTable.Load(
        SeasonsGameContent.AssetRoot + "objects/interaction_warps.tsv",
        new("Seasons interaction warps", GeneratedTableKeySemantics.Unique,
            ["id", "subid", "dest-group", "dest-room", "transition", "position", "warp-transition-2", "source"],
            ["id", "subid"], headerRequired: true));

    internal static Warp Create(NativeObjectInstruction source, OracleRoomData room, Vector2 position)
    {
        var row = Destinations.Rows.SingleOrDefault(r => r.HexByte(0) == source.Id && r.HexByte(1) == source.SubId)
            ?? throw new InvalidOperationException($"{source.Source}: missing warp for ${source.Id:x2}:${source.SubId:x2}.");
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

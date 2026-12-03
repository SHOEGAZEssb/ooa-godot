using Oracle.Core;
using System.Security.Cryptography;

internal static class LogicalRoomScrollChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Seasons;
        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
        using var enters = Open("seasons.orat");
        var tilesets = RoomTilesetCatalog.Read(enters, game);
        using var maps = Open("seasons.orly");
        var layouts = LayoutPack.Read(maps, game);
        using var motions = Open("seasons.orwk");
        var walking = GroundWalking.Read(motions, game);
        using var warpData = Open("seasons.orwp");
        var warps = WarpCatalog.Read(warpData, game);
        using var edgeData = Open("seasons.orst");
        var edges = OverworldEdges.Read(edgeData, game);
        using var agesWarpData = Open("ages.orwp");
        var agesWarps = WarpCatalog.Read(agesWarpData, Game.Ages);
        using var agesEdgeData = Open("ages.orst");
        var agesEdges = OverworldEdges.Read(agesEdgeData, Game.Ages);

        Require(edges.HasSpecialHandler(new(0, 0x40)) && edges.Neighbor(new(0, 0x40), ScreenEdge.Right, 154, warps) is null,
            "The original Lost Woods handler must not be bypassed.");
        Require(agesEdges.HasSpecialHandler(new(0, 0x70)) && agesEdges.Neighbor(new(0, 0x38), ScreenEdge.Down, 0x50, agesWarps) is null,
            "The original forest or Maku edge warp must not be bypassed.");
        Require(edges.Neighbor(new(0, 0x0f), ScreenEdge.Right, 154, warps) is null &&
            edges.Neighbor(new(4, 0x04), ScreenEdge.Right, 234, warps) is null, "Map edges must not wrap or guess dungeon rooms.");

        VerifyGrid(agesEdges, agesWarps, 14, "ec05bc7ecce852adec44b4297c1e6f8fc9a0eadf8805659738ab7e215c32ad88");
        VerifyGrid(edges, warps, 16, "cca28b58ce5b6fb7f6fedfd6a171c3142869567eeb2df9b46314da55934566d7");

        var admitted = new Dictionary<LayoutAddress, LogicalRoomGround>();
        foreach (var room in new byte[] { 0x14, 0x15, 0x24 })
        {
            var location = new LayoutAddress(0, room);
            var selection = tilesets.SeasonsRoom(0, room, Season.Spring);
            using var bytes = Open($"seasons-metatiles-{MetatileProperties.Key(selection)}.ormt");
            var (collision, terrain) = MetatileProperties.Read(bytes, game, selection).Compose(layouts.Get(selection.Layout), false);
            admitted.Add(location, new(location, selection.Tileset, collision, terrain));
        }

        LogicalRoomWalk Walk(WalkingPosition start)
            => new(walking, edges, warps, room => admitted.GetValueOrDefault(room), admitted[new(0, 0x14)], start);

        Require(SmallRoomScroll.PixelPosition(new(0x9780, 0x3880), null) == (151, 56) &&
            SmallRoomScroll.PixelPosition(new(0xf780, 0x3880), ScreenEdge.Left) == (-9, 56) &&
            SmallRoomScroll.PixelPosition(new(0x6880, 0xf600), ScreenEdge.Up) == (104, -10),
            "Drawing must distinguish high positive pixels from wrapped scroll drift.");

        var horizontal = Walk(new(0x9680, 0x3880));
        Cross(horizontal, DPad.Right, ScreenEdge.Right, 5, 0x15, new(0x0980, 0x3880),
            "6eb4e152d0ce0325c10f5aeb72fe647ac59798a25c599f7949a0b68ceee42799");
        Cross(horizontal, DPad.Left, ScreenEdge.Left, 4, 0x14, new(0x9780, 0x3880),
            "9b7dbd394bfa8a42cfeab1508dc00fcbfe637be341f5f00071a4a31886739caa");
        horizontal.Tick(DPad.Left);
        Require(horizontal.Position == new WalkingPosition(0x9680, 0x3880), "Control did not resume after the horizontal round trip.");

        var vertical = Walk(new(0x6880, 0x7700));
        Cross(vertical, DPad.Down, ScreenEdge.Down, 3, 0x24, new(0x6880, 0x0900),
            "c8d4636136bae7174eb7ad7c1160204cc2177f0226ccd44cd162ab20b1f359af");
        Cross(vertical, DPad.Up, ScreenEdge.Up, 4, 0x14, new(0x6880, 0x7600),
            "07cd60edd5308cfa01a1d72da50cb4609d578f060aecf898ea9d8e99c99fad95");
        vertical.Tick(DPad.Up);
        Require(vertical.Position == new WalkingPosition(0x6880, 0x7500), "Control did not resume after the vertical round trip.");

        var unavailable = new LogicalRoomWalk(walking, edges, warps, _ => null, admitted[new(0, 0x14)], new(0x9680, 0x3880));
        for (var tick = 0; tick < 10; tick++)
            unavailable.Tick(DPad.Right);
        Require(unavailable.Scrolling is null && unavailable.Room.Address.Index == 0x14,
            "A missing imported neighbor must not start a scroll.");

        static void Cross(LogicalRoomWalk walk, DPad input, ScreenEdge direction, int approach, byte destination,
            WalkingPosition landing, string digest)
        {
            var source = walk.Room.Address;
            for (var tick = 0; tick < approach; tick++)
                walk.Tick(input);
            Require(walk.Scrolling == direction && walk.Destination == new LayoutAddress(0, destination), "Grid admission chose the wrong edge or destination.");
            using var bytes = new MemoryStream();
            using var writer = new BinaryWriter(bytes);
            var duration = SmallRoomScroll.DurationFor(direction);
            for (var tick = 1; tick <= duration; tick++)
            {
                Require(walk.Room.Address == source, "The active room changed before native handoff.");
                walk.Tick(tick % 2 == 0 ? DPad.Up : DPad.Left);
                var frame = walk.ScrollFrame;
                writer.Write(direction is ScreenEdge.Up or ScreenEdge.Down
                    ? unchecked((byte)(frame.CameraY - 16)) : frame.CameraX);
                writer.Write(frame.Position.Y);
                writer.Write(frame.Position.X);
                writer.Write(frame.State);
                writer.Write(frame.ScrollMode);
            }
            var hash = Convert.ToHexString(SHA256.HashData(bytes.ToArray())).ToLowerInvariant();
            Require(hash == digest && walk.Room.Address.Index == destination && walk.Position == landing && walk.Scrolling is null,
                $"Native logical-room scroll differs for {direction}: {hash}.");
        }
    }

    private static void VerifyGrid(OverworldEdges edges, WarpCatalog warps, int grid, string nativeHash)
    {
        using var rows = new MemoryStream();
        ReadOnlySpan<byte> positions = [0x20, 0x78];
        for (var y = 0; y < grid; y++)
        for (var x = 0; x < grid; x++)
        for (var direction = 0; direction < 4; direction++)
        foreach (var position in positions)
        {
            var next = edges.Neighbor(new(0, (byte)(y * 16 + x)), (ScreenEdge)direction, position, warps);
            rows.WriteByte((byte)(next.HasValue ? 1 : 0));
            rows.WriteByte(next?.Index ?? 0);
        }
        var actual = Convert.ToHexString(SHA256.HashData(rows.ToArray())).ToLowerInvariant();
        Require(actual == nativeHash, $"{warps.Game}: native ordinary grid lookup differs ({actual}).");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidDataException(message);
    }
}

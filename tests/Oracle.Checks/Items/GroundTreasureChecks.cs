using Oracle.Core;

internal static class GroundTreasureChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Ages;
        var address = new LayoutAddress(4, 6);
        using var objects = Open("ages.orob");
        var roomObjects = RoomObjectCatalog.Read(objects, game);
        Require(roomObjects.FixedHeartPiece(address) == new GroundTreasurePlacement(4, 6, 0x38, 0x48, 0x2b, 0),
            "The original ground heart placement changed.");
        Require(roomObjects.FixedHeartPiece(new(4, 7)) is null, "A room without the original spawner received a heart.");
        var awarded = 0;
        var pickup = new GroundTreasure(new(0x4800, 0x3800), 0, () => awarded++);
        var boundaryMiss = new WalkingPosition(0x5400, 0x3200);
        var hit = new WalkingPosition(0x5300, 0x3200);
        pickup.Tick(boundaryMiss);
        pickup.Tick(boundaryMiss);
        Require(awarded == 0 && pickup.Visible, "The native right-edge boundary must miss.");
        pickup.Tick(hit);
        Require(awarded == 1 && pickup.TextRequested && pickup.RoomFlags == GroundTreasure.ItemObtained,
            "The contact must award the original item and set the one-time flag.");
        pickup.Reload();
        pickup.Tick(hit);
        pickup.Tick(hit);
        Require(awarded == 1 && !pickup.Visible && !pickup.TextRequested, "Collected treasure respawned on reload.");

        using var choices = Open("ages.orat");
        var choice = RoomTilesetCatalog.Read(choices, game).AgesRoom(address.Group, address.Index);
        using var properties = Open($"ages-metatiles-{MetatileProperties.Key(choice)}.ormt");
        using var layouts = Open("ages.orly");
        var (collision, terrain) = MetatileProperties.Read(properties, game, choice)
            .Compose(LayoutPack.Read(layouts, game).Get(choice.Layout), largeLogicalGroup: true);
        using var movement = Open("ages.orwk");
        using var edges = Open("ages.orst");
        using var warps = Open("ages.orwp");
        var room = new LogicalRoomGround(address, choice.Tileset, collision, terrain);
        var walk = new LogicalRoomWalk(GroundWalking.Read(movement, game), OverworldEdges.Read(edges, game), WarpCatalog.Read(warps, game),
            _ => null, room, new(0x4800, 0x3800));
        walk.EnableGroundTreasures(Admission);
        walk.Tick(DPad.None);
        Require(walk.RoomTreasure is { Visible: true } && walk.HeartPieces == 0,
            "The generic room must spawn the native treasure before checking contact.");
        walk.Tick(DPad.None);
        Require(walk.RoomTreasure?.TextRequested == true && walk.ControlsLocked && walk.HeartPieces == 1 &&
            (walk.RoomFlags & GroundTreasure.ItemObtained) != 0, "Generic pickup, item flag, and textbox did not agree.");
        var frozen = walk.Position;
        walk.Tick(DPad.Right);
        Require(walk.Position == frozen && walk.ControlsLocked, "Movement escaped the treasure textbox.");
        walk.Tick(DPad.Right, itemTextClosed: true);
        Require(walk.Position == frozen && walk.RoomTreasure?.TextRequested == false, "Closing text consumed movement early.");
        walk.EnableGroundTreasures(Admission);
        walk.Tick(DPad.None);
        walk.Tick(DPad.None);
        Require(walk.RoomTreasure is { Visible: false, TextRequested: false } && walk.HeartPieces == 1,
            "Readmitting the room treasure lost its collected item flag.");

        GroundTreasurePlacement? Admission(LogicalRoomGround current) => roomObjects.FixedHeartPiece(current.Address);
        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }

    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidOperationException(problem);
    }
}

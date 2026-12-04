using Oracle.Core;

internal static class HeartPieceProgressionChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, 0x0d, 0x47, 0x78, 0x38, DPad.Up, 811);
        Verify(Game.Seasons, 0x2d, 0x14, 0x38, 0x18, DPad.Left, 797);

        void Verify(Game game, byte index, byte start, byte x, byte y, DPad approach, int awardFrame)
        {
            var name = game.ToString().ToLowerInvariant();
            var address = new LayoutAddress(0, index);
            using var objects = Open("orob");
            var catalog = RoomObjectCatalog.Read(objects, game);
            var expected = new GroundTreasurePlacement(0, index, y, x, 0x2b, 0);
            Check(catalog.FixedHeartPiece(address) == expected, "native fixed producer and position");
            Check(catalog.FixedHeartPiece(new(0, 0x10)) is null, "no pickup in a room without a producer");
            using var tilePack = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tilePack, game);
            var choice = game == Game.Ages ? tilesets.AgesRoom(0, index) : tilesets.SeasonsRoom(0, index, Season.Spring);
            using var layoutBytes = Open("orly");
            var layout = LayoutPack.Read(layoutBytes, game).Get(choice.Layout);
            using var properties = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var (collisions, terrain) = MetatileProperties.Read(properties, game, choice).Compose(layout, false);
            var room = new LogicalRoomGround(address, choice.Tileset, collisions, terrain);
            using var walkBytes = Open("orwk");
            var walking = GroundWalking.Read(walkBytes, game);
            using var edgeBytes = Open("orst");
            var edges = OverworldEdges.Read(edgeBytes, game);
            using var warpBytes = Open("orwp");
            var warps = WarpCatalog.Read(warpBytes, game);
            using var timingBytes = Open("orhc", "-heart-piece");
            var timing = HeartPieceAwardTiming.Read(timingBytes, game);

            for (var pieces = 0; pieces < 4; pieces++)
            {
                var walk = new LogicalRoomWalk(walking, edges, warps, _ => null, room, RoomTileState.CellCenter(start));
                walk.EnableGroundEffects(initialFacing: approach == DPad.Up ? 0 : 3);
                walk.EnableGroundTreasures(Admission);
                walk.LoadHeartPieces(pieces);
                walk.Vitality.QueueHit(new(0xf8, 0, 0, 0, EnemyContact.Body));
                walk.Tick(DPad.None);
                Check(walk.Vitality.Health == 8 && walk.HeartPieces == pieces &&
                    walk.RoomTreasure is { Visible: true, TextRequested: false }, "spawn before contact");

                for (var i = 0; i < 16 && walk.RoomTreasure?.TextRequested != true; i++)
                    walk.Tick(approach);
                Check(walk.HeartPieces == pieces + 1 && walk.HeartPieceAwardNumber == pieces + 1 &&
                    walk.Vitality.Health == 8 && walk.ControlsLocked &&
                    (walk.RoomFlags & GroundTreasure.ItemObtained) != 0, $"pickup before text effect, prior pieces {pieces}");
                var stopped = walk.Position;
                using var textBytes = Open("ordg", $"-heart-piece-{pieces + 1}");
                var box = NativeTextbox.Read(textBytes, expectedIndex: 0x17);
                box.Open();

                for (var i = 0; i < 4096 && box.IsOpen; i++)
                {
                    var publication = box.PublicationIndex;
                    if (pieces == 3 && publication == awardFrame - 1)
                    {
                        Check(box.AwaitsInput, "fourth-piece award waits at the original acknowledgement");
                        box.Tick(aOrBPressed: false, otherPressed: true);
                        Check(box.PublicationIndex == publication && walk.Vitality.MaxHealth == 12,
                            "movement cannot acknowledge the fourth-piece award");
                    }
                    box.Tick(box.AwaitsInput);
                    publication = box.PublicationIndex;
                    walk.AdvanceHeartPiecePresentation(publication, timing);
                    walk.Tick(approach, itemTextClosed: !box.IsOpen);
                    Check(walk.Position == stopped, "movement locked during the award");
                    if (publication < 0)
                        break;
                    var upgraded = pieces == 3 && publication >= awardFrame;
                    var count = pieces == 3 && publication >= 210 ? 0 : pieces + 1;
                    Check(walk.HeartPieces == count && walk.Vitality.MaxHealth == (upgraded ? 16 : 12) &&
                        walk.Vitality.Health == (upgraded ? 16 : publication >= awardFrame ? 12 : 8),
                        $"native count and health on publication {publication}, prior pieces {pieces}");
                }
                Check(!box.IsOpen && walk.RoomTreasure?.TextRequested == false && walk.HeartPieceAwardNumber == 0,
                    "final dismissal clears the active award");
                walk.EnableGroundTreasures(Admission);
                walk.Tick(DPad.None);
                walk.Tick(DPad.None);
                Check(walk.RoomTreasure is { Visible: false, TextRequested: false } &&
                    walk.Vitality.MaxHealth == (pieces == 3 ? 16 : 12), "readmission does not repeat the award");
            }

            GroundTreasurePlacement? Admission(LogicalRoomGround current) => catalog.FixedHeartPiece(current.Address);
            Stream Open(string extension, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + extension));
            void Check(bool success, string label)
            {
                if (!success)
                    throw new InvalidDataException($"{game} {address} heart-piece replay differs: {label}.");
            }
        }
    }
}

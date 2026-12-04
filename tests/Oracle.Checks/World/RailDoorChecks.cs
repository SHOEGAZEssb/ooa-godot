using System.Security.Cryptography;
using Oracle.Core;

internal static class RailDoorChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, 0x33, 0x2f, 0x3d, 0x0c, 0xac, DPad.Left, 86,
            "bed2b6b93dd124804c3417f39db180a7c667c00a60ead9fac71430d63ab1ada2",
            "cdcae12b01b6c11e5641af4f13f27518be0816ff01cb3fe790b24fce2eaee644",
            "807deb2815c4918674e18b532726cdcff5a96426d40dd655d62450c40df90092");
        Verify(Game.Seasons, 0x15, 0x0f, 0x28, 0x07, 0xa7, DPad.Left, 70,
            "45f1fe75ac73161e687c9e0cb843e697c82ffe87cf492c01e9a68c9b1981974f",
            "8b021c177ff7ed1b32aaffbe77ee38fcc6d0d7e6d5b1bccbf03830cd0a8ebcb2",
            "aee78b0c1ac9a1fbadcab3902c06d5c3cae5f8aa429e4f22543d1df2abd45d14");

        void Verify(Game game, byte index, byte next, byte start, byte door, byte incoming, DPad approach,
            int departure, string expectedApproach, string expectedScroll, string expectedArrival)
        {
            var name = game.ToString().ToLowerInvariant();
            var source = new LayoutAddress(4, index);
            var target = new LayoutAddress(4, next);
            using var tilePack = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tilePack, game);
            using var layoutBytes = Open("orly");
            var layouts = LayoutPack.Read(layoutBytes, game);
            using var loadBytes = Open("orlr");
            var load = RoomLoadRules.Read(loadBytes, game);
            var (initial, floor) = Load(source);
            var (destination, destinationFloor) = Load(target);

            using var walkBytes = Open("orwk");
            using var edgeBytes = Open("orst");
            using var warpBytes = Open("orwp");
            using var motionBytes = Open("orfl");
            using var placementBytes = Open("orsd");
            using var cartBytes = Open("ormc");
            using var railBytes = Open("orrd");
            using var dungeonBytes = Open("ordl");
            var walk = new LogicalRoomWalk(GroundWalking.Read(walkBytes, game), OverworldEdges.Read(edgeBytes, game),
                WarpCatalog.Read(warpBytes, game), address => address == target ? destination : null, initial,
                RoomTileState.CellCenter(start));
            walk.EnableGroundEffects(initialFacing: approach == DPad.Up ? 0 : 3);
            walk.EnableDungeonFloors(DungeonLayoutCatalog.Read(dungeonBytes, game));
            walk.EnableMinecarts(DungeonStaticObjects.Read(placementBytes, game), MinecartRules.Read(cartBytes, game),
                ActorMotion.Read(motionBytes, game), room => SelectFloor(room).Layout);
            walk.EnableRailDoors(RailDoorRules.Read(railBytes, game), SelectFloor);

            using var bytes = new MemoryStream();
            using var trace = new BinaryWriter(bytes);
            for (var tick = 1; tick <= departure; tick++)
            {
                walk.Tick(tick < 34 ? approach : DPad.None);
                var tile = walk.ChangedTiles.GetValueOrDefault(door, floor.Layout.TileAt(door & 15, door >> 4));
                Check(tile == (tick >= departure - 17 ? 0x5e : 0x7c), $"source logical rail change at {tick}: {tile:x2}, pos={walk.Position}, cart={walk.ActiveMinecart?.Phase}, facing={walk.Facing}, track={floor.Layout.TileAt(door & 15, (door >> 4) + 1):x2}");
                Check(walk.Collisions[door] == (tick >= departure - 11 ? 0x17 : 0x0f), $"source rail collision at {tick}");
                Check((walk.RailDoorVisual is not null) == (tick >= departure - 17 && tick < departure - 11),
                    $"source graphics interleave at {tick}");
                Check((walk.Scrolling is not null) == (tick == departure), $"scroll request at {tick}");
                Record(walk.Position);
                trace.Write(tile);
                trace.Write(walk.Collisions[door]);
                trace.Write(walk.Scrolling is not null);
            }
            CheckHash(expectedApproach, "departure");
            Check(walk.Destination == target && walk.DestinationTileChanges?.GetValueOrDefault(incoming) == 0x5e,
                "destination rail must be staged open before the scroll");

            for (var tick = 1; tick <= 44; tick++)
            {
                walk.Tick(DPad.None);
                var frame = walk.LargeScrollFrame ?? throw new InvalidDataException("Rail scroll did not start.");
                Record(frame.Position);
                trace.Write(unchecked((byte)frame.Camera.X));
                trace.Write(unchecked((byte)frame.Camera.Y));
                trace.Write(frame.Scy);
                trace.Write(frame.State);
                trace.Write(frame.ScrollMode);
            }
            CheckHash(expectedScroll, "scroll");
            Check(walk.Room.Address == target && walk.CompletedCrossings == 1, "arrival in the correct dungeon room");

            for (var tick = 1; tick <= 28; tick++)
            {
                walk.Tick(DPad.None);
                var tile = walk.ChangedTiles.GetValueOrDefault(incoming, destinationFloor.Layout.TileAt(incoming & 15, incoming >> 4));
                Check(tile == (tick < 23 ? 0x5e : 0x7e) && walk.Collisions[incoming] == (tick < 23 ? 0x17 : 0x0f),
                    $"arrival door closing on update {tick}: tile={tile:x2} coll={walk.Collisions[incoming]:x2}");
                Check((walk.RailDoorVisual is not null) == (tick is >= 17 and < 23), $"arrival graphics interleave at {tick}");
                Check(walk.ActiveMinecart is { Phase: MinecartPhase.Riding }, $"cart continues into destination on update {tick}");
                Record(walk.Position);
                trace.Write(tile);
                trace.Write(walk.Collisions[incoming]);
            }
            CheckHash(expectedArrival, "arrival");

            (LogicalRoomGround Ground, RoomFloorMap Floor) Load(LayoutAddress address)
            {
                var choice = game == Game.Ages ? tilesets.AgesRoom(4, address.Index)
                    : tilesets.SeasonsRoom(4, address.Index, Season.Spring);
                var active = load.ActiveMask(address, _ => 0, _ => false);
                choice = load.Select(address, choice, active, false);
                var layout = load.Apply(layouts.Get(choice.Layout), active);
                using var props = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
                var metatiles = MetatileProperties.Read(props, game, choice);
                var (collision, terrain) = metatiles.Compose(layout, true);
                return (new(address, choice.Tileset, collision, terrain) { DungeonIndex = choice.DungeonIndex },
                    new(layout, choice.CollisionIndex, metatiles));
            }

            RoomFloorMap SelectFloor(LogicalRoomGround room) => room.Address == source ? floor : destinationFloor;

            void Check(bool success, string label)
            {
                if (!success)
                    throw new InvalidDataException($"{game} {source} to {target}: {label}.");
            }

            void CheckHash(string expected, string label)
            {
                var actual = Convert.ToHexString(SHA256.HashData(bytes.ToArray())).ToLowerInvariant();
                Check(actual == expected, $"{label} trace hash differs: {actual}");
                bytes.SetLength(0);
            }

            void Record(WalkingPosition position)
            {
                trace.Write(position.Y);
                trace.Write(position.X);
            }

            Stream Open(string extension, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + extension));
        }
    }
}

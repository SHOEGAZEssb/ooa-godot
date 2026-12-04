using System.Security.Cryptography;
using Oracle.Core;

internal static class GaleTravelChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, 0x55, 0x45, [0x13, 0x78, 0xc1], 0x34);
        Verify(Game.Seasons, 0x1f, 0x47, [0x10, 0x67, 0xf8], 0x33);

        void Verify(Game game, byte index, byte start, byte[] visits, byte landing)
        {
            var name = game.ToString().ToLowerInvariant();
            var room = new LayoutAddress(0, index);
            using var tilesetBytes = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tilesetBytes, game);
            using var layouts = Open("orly");
            var pack = LayoutPack.Read(layouts, game);
            var destination = Ground(new(0, visits[^1]));
            LogicalRoomGround Ground(LayoutAddress requested)
            {
                var selection = game == Game.Ages ? tilesets.AgesRoom(requested.Group, requested.Index)
                    : tilesets.SeasonsRoom(requested.Group, requested.Index, Season.Spring);
                var layout = pack.Get(selection.Layout);
                using var props = Open("ormt", $"-metatiles-{MetatileProperties.Key(selection)}");
                var (collisions, terrain) = MetatileProperties.Read(props, game, selection).Compose(layout, false);
                return new(requested, selection.Tileset, collisions, terrain);
            }
            using var walking = Open("orwk");
            using var edges = Open("orst");
            using var warps = Open("orwp");
            var position = RoomTileState.CellCenter(start);
            var walk = new LogicalRoomWalk(GroundWalking.Read(walking, game), OverworldEdges.Read(edges, game),
                WarpCatalog.Read(warps, game), address => address == destination.Address ? destination : null, Ground(room), position);
            walk.EnableGroundEffects(initialFacing: 1);
            using var destinationBytes = Open("orgt");
            using var seedRules = Open("oret");
            var destinations = GaleTravelCatalog.Read(destinationBytes, game);
            walk.EnableGaleTravel(destinations, EmberSeedRules.Read(seedRules, game));
            walk.Inventory.Grant(InventoryItem.SeedSatchel, 1);
            walk.SelectSatchelSeed(SatchelSeed.Gale);
            walk.SetGaleSeeds(2);
            foreach (var visit in visits)
                walk.SeedRoomFlags(new(0, visit), DungeonMapRules.VisitedFlag);
            for (var tick = 0; tick < 6; tick++)
                walk.Tick(DPad.Right);
            Check(walk.Position == position with { X = (ushort)(position.X + 0x600) }, "native walking approach");
            using var buffer = new MemoryStream();
            using var trace = new BinaryWriter(buffer);
            for (var tick = 1; tick <= 140; tick++)
            {
                walk.Tick(DPad.None, tick == 1 ? ItemButtons.B : ItemButtons.None);
                var seed = walk.GaleSeed ?? throw new InvalidDataException("Gale Seed disappeared before menu.");
                Check(walk.GaleSeeds == 1 && (walk.GaleMenu is not null) == (tick == 140), $"seed count or menu timing on update {tick}");
                if (tick >= 16)
                    Check(walk.ControlsLocked, "Gale Seed did not lock controls after catching Link");
                trace.Write((byte)seed.Phase);
                trace.Write(seed.Z);
            }
            Check(Convert.ToHexString(SHA256.HashData(buffer.ToArray())).ToLowerInvariant() ==
                "ad026b23941f44706ad435b437e9bd55160afb5accf622ad1343b3e1b0e6bfb9", "native height and phase trace");

            var menu = walk.GaleMenu!;
            Check(menu.Destinations.Select(row => row.Room.Index).SequenceEqual(visits), "native visited-only destination list");
            var inputs = new[] { DPad.Right, DPad.Right, DPad.Right, DPad.Left, DPad.Up, DPad.Down };
            byte[] expected = [visits[1], visits[2], visits[0], visits[2], visits[1], visits[2]];
            foreach (var (direction, expectedRoom) in inputs.Zip(expected))
                Check(menu.Move(direction) && menu.Selected.Room.Index == expectedRoom, "native menu direction and wrapping");
            Check(menu.Selected.LandingTile == landing, "native landing tile");
            Check(walk.ConfirmGaleDestination(), "visited destination did not admit its imported room");
            for (var tick = 0; tick < 32; tick++)
                walk.Tick(DPad.Right);
            Check(walk.Room.Address == destination.Address && walk.Position == RoomTileState.CellCenter(landing),
                "room handoff did not use the imported native landing");
            using var arrival = new MemoryStream();
            using var arrivalTrace = new BinaryWriter(arrival);
            for (var tick = 1; tick <= 63; tick++)
            {
                walk.Tick(DPad.Right);
                arrivalTrace.Write((byte)(tick < 63 ? 10 : 1));
                arrivalTrace.Write((byte)(tick == 63 ? 0 : walk.GaleCollapsed ? 2 : 1));
                arrivalTrace.Write((byte)(walk.Position.Y >> 8));
                arrivalTrace.Write(walk.GaleElevation ?? (short)0);
                Check(walk.Position.X == RoomTileState.CellCenter(landing).X && walk.ControlsLocked, "movement escaped the arrival gate");
            }
            Check(Convert.ToHexString(SHA256.HashData(arrival.ToArray())).ToLowerInvariant() ==
                "fa848fbf825c2410077e60979c4b796c7d8696a642c7853b8813692d98f12365", "native falling arrival trace");
            walk.Tick(DPad.None);
            Check(!walk.ControlsLocked && walk.GaleElevation is null, "normal controls did not resume after landing");
            Check(destinations.Open(0, _ => 0) is null && destinations.Open(2, _ => 0xff) is null, "empty or invalid group");
            if (game == Game.Ages)
            {
                var candidate = new LayoutAddress(0, 0xac);
                Check(destinations.Open(0, address => address == candidate ? (byte)0x10 : (byte)0) is null,
                    "unplanted scent tree was offered");
                Check(destinations.Open(0, address => address == candidate ? (byte)0x90 : (byte)0)?.Selected.Room == candidate,
                    "planted and visited scent tree was not offered");
            }

            void Check(bool success, string failure)
            {
                if (!success)
                    throw new InvalidDataException($"{game} Gale Seed: {failure}");
            }

            Stream Open(string suffix, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + suffix));
        }
    }
}

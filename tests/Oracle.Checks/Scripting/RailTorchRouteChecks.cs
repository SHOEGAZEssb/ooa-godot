using Oracle.Core;

internal static class RailTorchRouteChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Seasons;
        var source = new LayoutAddress(4, 0x65);
        var target = new LayoutAddress(4, 0x64);
        using var tilePack = Open("orat");
        var tilesets = RoomTilesetCatalog.Read(tilePack, game);
        using var layoutBytes = Open("orly");
        var layouts = LayoutPack.Read(layoutBytes, game);
        using var loadBytes = Open("orlr");
        var load = RoomLoadRules.Read(loadBytes, game);
        var (ground, floor) = Load(source);
        var (destination, destinationFloor) = Load(target);

        using var walking = Open("orwk");
        using var edges = Open("orst");
        using var warps = Open("orwp");
        var walk = new LogicalRoomWalk(GroundWalking.Read(walking, game), OverworldEdges.Read(edges, game),
            WarpCatalog.Read(warps, game), address => address == target ? destination : null, ground,
            RoomTileState.CellCenter(0x94));
        walk.EnableGroundEffects(initialFacing: 3);

        using var cartBytes = Open("ormc");
        using var placements = Open("orsd");
        using var dungeon = Open("ordl");
        using var rail = Open("orrd");
        using var motionBytes = Open("orfl");
        var motion = ActorMotion.Read(motionBytes, game);
        walk.EnableDungeonFloors(DungeonLayoutCatalog.Read(dungeon, game));
        walk.EnableMinecarts(DungeonStaticObjects.Read(placements, game), MinecartRules.Read(cartBytes, game),
            motion, room => Floor(room).Layout);
        walk.EnableRailDoors(RailDoorRules.Read(rail, game), Floor);

        using var objects = Open("orob");
        var catalog = RoomObjectCatalog.Read(objects, game);
        using var scripts = Open("orsc");
        var scriptCatalog = DungeonScriptCatalog.Read(scripts, game);
        walk.EnableTorches((room, tiles) => RoomTorches.Admit(Floor(room).Layout, tiles, Floor(room).Metatiles,
            catalog.Select(room.Address.Group, room.Address.Index)));
        walk.EnableRewards((room, tiles) => new(scriptCatalog, catalog.Select(room.Address.Group, room.Address.Index),
            tiles, Floor(room).Metatiles, room.DungeonIndex));
        using var ember = Open("oret");
        walk.EnableEmberSeeds(EmberSeedRules.Read(ember, game), motion);
        using var ranged = Open("orer");
        walk.EnableRangedSeeds(RangedEmberRules.Read(ranged, game),
            room => new(Floor(room).Layout, Floor(room).CollisionIndex));
        walk.Inventory.Grant(walk.RangedSeedLauncher, 1);
        walk.SetEmberSeeds(5);
        for (var tick = 0; tick < 158; tick++)
        {
            walk.Tick(tick < 16 ? DPad.Up : tick < 50 ? DPad.Left : DPad.None);
            Check((walk.Scrolling is not null) == (tick is >= 101 and < 157), tick, "west scroll");
        }
        Check(walk.Room.Address == target && walk.Position == new WalkingPosition(231 << 8, 136 << 8), 158, "rail arrival");

        for (var tick = 0; tick < 232; tick++)
        {
            var heading = tick switch { 125 => DPad.Down, 143 or 189 => DPad.Up, _ => DPad.None };
            walk.Tick(heading, heading == DPad.None ? ItemButtons.None : ItemButtons.B);
            Check(walk.ActiveMinecart is { Phase: MinecartPhase.Riding }, tick, "continued cart travel");
            Check(walk.ChangedTiles.GetValueOrDefault(0x88, (byte)8) == (tick < 135 ? 8 : 9) &&
                walk.ChangedTiles.GetValueOrDefault(0x37, (byte)8) == (tick < 154 ? 8 : 9) &&
                walk.ChangedTiles.GetValueOrDefault(0x34, (byte)8) == (tick < 200 ? 8 : 9), tick, "torch order and timing");
            Check(walk.ChangedTiles.GetValueOrDefault(0x95, (byte)0xa3) == (tick < 227 ? 0xa3 : 0xf1), tick, "chest appearance");
            Check((walk.RoomFlags & 0x80) == (tick < 201 ? 0 : 0x80), tick, "persistent solved flag");
            Check(walk.EmberSeeds == (tick < 125 ? 5 : tick < 143 ? 4 : tick < 189 ? 3 : 2), tick, "Ember stock");
            var launched = tick switch
            {
                125 => (138, 101, 16), 143 => (120, 91, 0), 189 => (74, 92, 0), _ => (0, 0, 0),
            };
            if (launched.Item1 != 0)
                Check(walk.RangedSeed is { } shot && (shot.Position.X >> 8, shot.Position.Y >> 8, shot.Angle) == launched,
                    tick, "rider-relative launch position");
        }

        static void Check(bool success, int tick, string field)
        {
            if (!success)
                throw new InvalidDataException($"Native Seasons Dancing Dragon {field} differs on update {tick}.");
        }

        (LogicalRoomGround Ground, RoomFloorMap Floor) Load(LayoutAddress address)
        {
            var choice = tilesets.SeasonsRoom(4, address.Index, Season.Spring);
            var active = load.ActiveMask(address, _ => 0, _ => false);
            choice = load.Select(address, choice, active, false);
            var layout = load.Apply(layouts.Get(choice.Layout), active);
            using var props = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var metatiles = MetatileProperties.Read(props, game, choice);
            var (collision, terrain) = metatiles.Compose(layout, true);
            return (new(address, choice.Tileset, collision, terrain) { DungeonIndex = choice.DungeonIndex },
                new(layout, choice.CollisionIndex, metatiles));
        }

        RoomFloorMap Floor(LogicalRoomGround room) => room.Address == source ? floor : destinationFloor;

        Stream Open(string extension, string infix = "")
            => File.OpenRead(Path.Combine(directory, "seasons" + infix + "." + extension));
    }
}

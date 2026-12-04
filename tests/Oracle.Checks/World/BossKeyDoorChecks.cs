using Oracle.Core;

internal static class BossKeyDoorChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, 0x12, 0x7e, 0x13, ScreenEdge.Right, new(0xda00, 0x7800), boss: true);
        Verify(Game.Seasons, 0x18, 0x07, 0x12, ScreenEdge.Up, new(0x7800, 0x1200), boss: true);
        Verify(Game.Ages, 0x1d, 0x07, 0x1a, ScreenEdge.Up, new(0x7800, 0x1200), boss: false);
        Verify(Game.Seasons, 0x0c, 0x07, 0x0b, ScreenEdge.Up, new(0x7800, 0x1200), boss: false);

        void Verify(Game game, byte index, byte tile, byte neighbor, ScreenEdge entrance, WalkingPosition position, bool boss)
        {
            var name = game.ToString().ToLowerInvariant();
            var address = new LayoutAddress(4, index);
            using var roomTilesets = Open("orat");
            var choices = RoomTilesetCatalog.Read(roomTilesets, game);
            var choice = game == Game.Ages ? choices.AgesRoom(4, index) : choices.SeasonsRoom(4, index, Season.Spring);
            using var layouts = Open("orly");
            var layout = LayoutPack.Read(layouts, game).Get(choice.Layout);
            using var metatileData = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var (collision, _) = MetatileProperties.Read(metatileData, game, choice).Compose(layout, choice.Layout.Group >= 4);
            using var roomEntries = Open("orad");
            var entries = RoomEntryCatalog.Read(roomEntries, game);
            var keyDoor = entries.KeyDoorsIn(layout).Single(door => door.Tile == tile);
            if (keyDoor.Kind != new DungeonDoorTile((byte)(0x70 + (boss ? 4 : 0) + (int)entrance), entrance, 0xa0, NeedsBossKey: boss))
                throw new InvalidDataException($"Native {game} {address} boss door did not import correctly.");

            var dungeon = choice.DungeonIndex;
            using var floorBytes = Open("ordl");
            var floors = DungeonLayoutCatalog.Read(floorBytes, game);
            if (floors.Neighbor(address, dungeon, entrance) != new LayoutAddress(4, neighbor))
                throw new InvalidDataException($"Native {game} {address} boss door neighbor did not import correctly.");
            using var hintBytes = Open("ordg", $"-text-{0x5100 + (boss ? 1 : 0):x4}");
            var hintText = NativeTextbox.Read(hintBytes, boss ? (byte)1 : (byte)0);
            hintText.Open();
            var textUpdates = 0;
            while (hintText.IsOpen && textUpdates < 700)
            {
                hintText.Tick(hintText.AwaitsInput);
                textUpdates++;
            }
            if (textUpdates >= 700)
                throw new InvalidDataException($"Native {game} Boss Key hint did not finish.");
            var bossTreasure = entries.ChestIn(4, game == Game.Ages ? (byte)0x23 : (byte)0x24)
                ?? throw new InvalidDataException("A verified native Boss Key descriptor is unavailable.");
            foreach (byte? keyDungeon in new byte?[] { null, (byte)(dungeon ^ 1), dungeon })
            {
                var inventory = new DungeonInventory();
                if (boss)
                {
                    inventory.Keys.Grant(dungeon);
                    inventory.Keys.Grant(dungeon);
                    if (keyDungeon is byte owner)
                        inventory.TryGrant(owner, bossTreasure);
                }
                else if (keyDungeon is byte smallOwner)
                {
                    inventory.Keys.Grant(smallOwner);
                    inventory.Keys.Grant(smallOwner);
                    if (smallOwner != dungeon)
                        inventory.GrantBossKey(dungeon);
                }
                var tileState = new RoomTileState(collision);
                var unlocks = new DungeonUnlocks((room, edge) => floors.Neighbor(new(4, room), dungeon, edge)?.Index);
                var keyDoors = new DungeonKeyDoors(tileState, index, dungeon, [keyDoor], unlocks, inventory.Keys, inventory.HasBossKey);
                var (button, walls) = entrance switch
                {
                    ScreenEdge.Up => ((byte)0, (byte)0xc0),
                    ScreenEdge.Right => ((byte)8, (byte)0x03),
                    _ => throw new InvalidOperationException("The selected native doors have different orientations."),
                };

                // Admit the collision push latch before the first charged update.
                keyDoors.Tick(position, position, button, (byte)entrance, walls, reservedFree: true);
                for (var tick = 1; tick <= 20; tick++)
                {
                    keyDoors.Tick(position, position, button, (byte)entrance, walls, reservedFree: true);
                    var opens = keyDungeon == dungeon;
                    if (keyDoors.MetatileAt(tile) != (opens && tick >= 11 ? 0xa0 : keyDoor.Kind.Closed) ||
                        keyDoors.CollisionAt(tile) != (opens && tick >= 17 ? 0 : 15) ||
                        unlocks.IsOpen(index, entrance) != (opens && tick >= 10) ||
                        unlocks.IsOpen(neighbor, (ScreenEdge)((int)entrance ^ 2)) != (opens && tick >= 10) ||
                        inventory.Keys.Count(dungeon) != (boss ? 2 : !opens ? 0 : tick < 10 ? 2 : 1) ||
                        inventory.HasBossKey(dungeon) != (boss ? opens : keyDungeon is not null && !opens) ||
                        keyDoors.HintRequested != (!opens && tick == 10 ? (ushort)(0x5100 + (boss ? 1 : 0)) : null) ||
                        keyDoors.KeySprite?.Height != (opens && tick >= 10 ? tick < 18 ? -4 : -8 : null))
                        throw new InvalidDataException($"Native {game} {address} boss door differs at push {tick}, key dungeon {keyDungeon}.");
                }
                var revisit = new DungeonKeyDoors(new(collision), index, dungeon, [keyDoor], unlocks, inventory.Keys, inventory.HasBossKey);
                if (revisit.MetatileAt(tile) != (keyDungeon == dungeon ? 0xa0 : keyDoor.Kind.Closed))
                    throw new InvalidDataException($"Native {game} {address} door did not restore its persistent edge.");
            }

            Stream Open(string extension, string key = "") => File.OpenRead(Path.Combine(directory, $"{name}{key}.{extension}"));
        }
    }
}

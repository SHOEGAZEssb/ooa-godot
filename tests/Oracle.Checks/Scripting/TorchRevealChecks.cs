using Oracle.Core;

internal static class TorchRevealChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, 0x55, 3, 0x4c, 2, 14, 30, null);
        Verify(Game.Seasons, 0x64, 4, 0x95, 3, 23, 39, 13);

        void Verify(Game game, byte room, byte dungeon, byte chest, int threshold, int puffTick, int chestTick, int? flagTick)
        {
            var name = game.ToString().ToLowerInvariant();
            var address = new LayoutAddress(4, room);
            using var objects = Open("orob");
            var records = RoomObjectCatalog.Read(objects, game).Select(4, room).ToArray();
            using var scripts = Open("orsc");
            var catalog = DungeonScriptCatalog.Read(scripts, game);
            using var tilePack = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tilePack, game);
            var choice = game == Game.Ages ? tilesets.AgesRoom(4, room) : tilesets.SeasonsRoom(4, room, Season.Spring);
            using var layoutBytes = Open("orly");
            var layout = LayoutPack.Read(layoutBytes, game).Get(choice.Layout);
            using var propertyBytes = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var properties = MetatileProperties.Read(propertyBytes, game, choice);
            var (collision, _) = properties.Compose(layout, true);

            if (layout.TileAt(chest & 15, chest >> 4) != 0xa3 || choice.DungeonIndex != dungeon ||
                RoomTorches.Admit(layout, new(collision), properties, records) is null)
                throw new InvalidDataException($"Native {game} {address} torch puzzle did not admit its pieces.");

            Replay(0, puffTick, chestTick, flagTick);
            Replay(0x80, game == Game.Ages ? puffTick : 2, game == Game.Ages ? chestTick : 18, null);
            Replay(0xa0, null, null, null);
            Replay(0, null, null, null, finish: false);

            void Replay(byte initialFlags, int? expectedPuff, int? expectedChest, int? expectedFlag, bool finish = true)
            {
                var roomTiles = new RoomTileState(collision);
                var rewards = new RoomRewardScripts(catalog, records, roomTiles, properties, dungeon);
                var flags = initialFlags;
                for (var tick = 1; tick <= 50; tick++)
                {
                    var cues = rewards.Tick(enemyCount: null, flags, litTorches: !finish || tick < 12 ? threshold - 1 : threshold);
                    var puff = cues.Any(cue => cue.Effect == RoomSceneEffect.SpawnPuff);
                    if (puff != (tick == expectedPuff) || (rewards.FlagsSetThisTick != 0) != (tick == expectedFlag) ||
                        roomTiles.MetatileOr(chest, 0xa3) != (tick >= expectedChest ? 0xf1 : 0xa3) ||
                        roomTiles.Collisions[chest] != (tick >= expectedChest ? 15 : 0))
                        throw new InvalidDataException($"Native {game} {address} torch reward mismatch at tick {tick}, room flags {flags:x2}.");
                    flags |= rewards.FlagsSetThisTick;
                }
            }

            Stream Open(string extension, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + extension));
        }
    }
}

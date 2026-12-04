using Oracle.Core;

internal static class SpinTerrainChecks
{
    internal static void Verify(string directory)
    {
        foreach (var game in new[] { Game.Ages, Game.Seasons })
        {
            var ages = game == Game.Ages;
            var room = new LayoutAddress(0, ages ? (byte)0x63 : (byte)0x1d);
            var target = ages ? 0x37 : 0x57;
            var original = ages ? 0xc8 : 0xe5;
            var replacement = ages ? 0x3a : 0x04;
            var nativeCutUpdate = ages ? 107 : 102;
            using var tileSource = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tileSource, game);
            var choice = ages ? tilesets.AgesRoom(0, room.Index) : tilesets.SeasonsRoom(0, room.Index, Season.Spring);
            using var layoutSource = Open("orly");
            var layout = LayoutPack.Read(layoutSource, game).Get(choice.Layout);
            using var physical = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var properties = MetatileProperties.Read(physical, game, choice);
            var (collisions, terrain) = properties.Compose(layout, ages);
            var ground = new LogicalRoomGround(room, choice.Tileset, collisions, terrain);
            using var walking = Open("orwk");
            using var edgeRules = Open("orst");
            using var warps = Open("orwp");
            using var bladeArt = Open("orsw", "-link-swing");
            using var spinArt = Open("orqv", "-sword-spin");
            using var rules = Open("orbk");
            using var drops = Open("orir");
            var terrainCuts = new SwordTerrainCuts(BreakableTiles.Read(rules, game), layout, properties, choice.CollisionIndex);
            var runner = new LogicalRoomWalk(GroundWalking.Read(walking, game), OverworldEdges.Read(edgeRules, game),
                WarpCatalog.Read(warps, game), _ => null, ground, RoomTileState.CellCenter(ages ? 0x46 : 0x66));
            runner.EnableGroundEffects(initialFacing: ages ? 1 : 0);
            runner.EnableSword(LinkSwordArtwork.Read(bladeArt, game), runner.Facing);
            runner.EnableSwordSpin(SwordSpinArtwork.Read(spinArt, game));
            runner.EnableSwordTerrain(_ => terrainCuts);
            runner.Inventory.Grant(InventoryItem.Sword, 1);
            runner.EnableItemDropRules(ItemDropRules.Read(drops, game), new OracleRandom(0x5070));
            runner.EnableGroundItemDrop(2);

            // The first tap points away from the test plant. Only the matching
            // rotation in the full spin may open that tile.
            var hits = new List<(int Update, SwordTerrainHit Hit)>();
            for (var update = 1; update <= 119; update++)
            {
                var direction = update <= 16 ? ages ? DPad.Right : DPad.Up
                    : !ages && update == 17 ? DPad.Left : DPad.None;
                runner.Tick(direction, update is >= 17 and <= 91 ? ItemButtons.B : ItemButtons.None);
                if (runner.SwordTerrainContact is { } hit)
                    hits.Add((update, hit));
                var tile = runner.MetatileAt(target, layout.TileAt(target & 15, target >> 4));
                Check(tile == (update < nativeCutUpdate ? original : replacement), $"target at {update} was {tile:x2}");
                if (update == nativeCutUpdate)
                    Check(runner.Collisions[target] == 0 && runner.TileDebris.Any(), "cut clears the wall and creates native debris");
            }

            var sweep = hits.Where(item => item.Hit.DuringSpin).ToArray();
            Check(sweep.Select(item => item.Update).SequenceEqual([95, 97, 100, 102, 105, 107, 110, 112]),
                "all eight directed probe ticks");
            Check(sweep.Count(item => item.Hit.Tile == target && item.Hit.Metatile == original && item.Hit.Changed) == 1,
                "native spin publishes one fresh target cut");
            Check(hits[^1] == (115, new SwordTerrainHit((byte)(ages ? 0x47 : 0x56), (byte)(ages ? 0x3a : 0x04), false, false)),
                "final centered check when control returns");

            Stream Open(string suffix, string infix = "")
                => File.OpenRead(Path.Combine(directory, game.ToString().ToLowerInvariant() + infix + "." + suffix));
            void Check(bool success, string detail)
            {
                if (!success)
                    throw new InvalidDataException($"Native {game} spin terrain mismatch: {detail}.");
            }
        }
    }
}

using System.Security.Cryptography;
using Oracle.Core;

internal static class OracleBombChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, 0x06, 0x52, 0xc5, "ca22e4f342c093fc22061243b1cc22ebff0dbafbb2299cbdcab586a5dec40747");
        Verify(Game.Seasons, 0x24, 0x61, 0xc4, "45896f3ff6d7ceb147c04323242e21b06361ab89cdc354ac5843186e14fb716e");

        void Verify(Game game, byte index, byte start, byte initial, string expected)
        {
            var name = game.ToString().ToLowerInvariant();
            var address = new LayoutAddress(0, index);
            using var tilePack = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tilePack, game);
            var choice = game == Game.Ages ? tilesets.AgesRoom(0, index) : tilesets.SeasonsRoom(0, index, Season.Spring);
            using var layoutBytes = Open("orly");
            var layout = LayoutPack.Read(layoutBytes, game).Get(choice.Layout);
            using var metatileBytes = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var properties = MetatileProperties.Read(metatileBytes, game, choice);
            var (collision, terrain) = properties.Compose(layout, false);
            var ground = new LogicalRoomGround(address, choice.Tileset, collision, terrain);
            using var walkingBytes = Open("orwk");
            var walking = GroundWalking.Read(walkingBytes, game);
            using var edgeBytes = Open("orst");
            var edges = OverworldEdges.Read(edgeBytes, game);
            using var warpBytes = Open("orwp");
            var warps = WarpCatalog.Read(warpBytes, game);
            using var tileRuleBytes = Open("orbk");
            var tileRules = BreakableTiles.Read(tileRuleBytes, game);
            using var bombRuleBytes = Open("orbu");
            var bombRules = OracleBombRules.Read(bombRuleBytes, game);
            using var bombArtBytes = Open("orbv", "-oracle-bomb");
            var art = OracleBombArtwork.Read(bombArtBytes, game);
            if (!art.Pose(1).ContainsAnyExcept((byte)0) || art.Pose(1).SequenceEqual(art.Pose(OracleBomb.BurstUpdate)))
                throw new InvalidDataException($"Native {game} bomb art lacks distinct item and burst poses.");

            var target = start - 16;
            var walk = new LogicalRoomWalk(walking, edges, warps, _ => null, ground, RoomTileState.CellCenter(start));
            walk.EnableGroundEffects(initialFacing: 0);
            walk.EnableBombs(bombRules, tileRules, _ => new(layout, choice.CollisionIndex, properties));
            walk.Inventory.Grant(InventoryItem.Bomb, 1);
            walk.SetBombStock(3);
            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            for (var tick = 1; tick <= 151; tick++)
            {
                // The native terrain benchmark keeps Link protected to isolate the item.
                walk.Vitality.BeginTerrainHazard(30);
                walk.Tick(DPad.None, tick is 1 or 24 ? ItemButtons.B : ItemButtons.None);
                byte cue = tick switch { 1 => 0x9c, 24 => 0x51, 39 or 55 => 0x52, 116 => 0x6f, _ => 0 };
                if (cue == 0 ? walk.Audio.Effects.Count != 0 : walk.Audio.Effects.Count != 1 || walk.Audio.Effects[0] != cue)
                    throw new InvalidDataException($"Native {game} {address} bomb cues differ at update {tick}: {string.Join(", ", walk.Audio.Effects)}.");
                var bomb = walk.Bomb;
                writer.Write((byte)(bomb?.Stage ?? 0));
                writer.Write(bomb?.Held ?? false);
                writer.Write((byte)walk.BombStock);
                writer.Write(walk.ChangedTiles.GetValueOrDefault(target, initial));
                writer.Write(walk.Collisions[target]);
                writer.Write(bomb?.Position.Y ?? 0);
                writer.Write(bomb?.Position.X ?? 0);
                writer.Write(bomb?.Z ?? 0);
            }
            var hash = Convert.ToHexString(SHA256.HashData(trace.ToArray())).ToLowerInvariant();
            if (hash != expected)
                throw new InvalidDataException($"Native {game} {address} bomb item trace differs: {hash}.");

            Stream Open(string extension, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + extension));
        }
    }
}

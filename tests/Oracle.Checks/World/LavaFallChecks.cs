using System.Security.Cryptography;
using Oracle.Core;

internal static class LavaFallChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, new(4, 0x6a), 0x64, "f5e00cffae1ef27316f26333f1142940562e7fcc02411c7149516adc6a5a18ba");
        Verify(Game.Seasons, new(1, 0x06), 0x43, "5593880332ea7a3e35c1e4b1b88cde980b32687f0ed2675f18f41cad82246724");

        void Verify(Game game, LayoutAddress address, byte start, string expected)
        {
            var name = game.ToString().ToLowerInvariant();
            using var tilePack = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tilePack, game);
            var choice = game == Game.Ages ? tilesets.AgesRoom(address.Group, address.Index)
                : tilesets.SeasonsRoom(address.Group, address.Index, Season.Spring);
            using var ruleBytes = Open("orlr");
            var load = RoomLoadRules.Read(ruleBytes, game);
            var active = load.ActiveMask(address, _ => 0, _ => false);
            choice = load.Select(address, choice, active, false);
            using var layoutBytes = Open("orly");
            var layout = load.Apply(LayoutPack.Read(layoutBytes, game).Get(choice.Layout), active);
            using var props = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var (collisions, terrain) = MetatileProperties.Read(props, game, choice).Compose(layout, address.Group >= 4);
            var ground = new LogicalRoomGround(address, choice.Tileset, collisions, terrain) { DungeonIndex = choice.DungeonIndex };
            using var walkBytes = Open("orwk");
            using var edgesBytes = Open("orst");
            using var warpBytes = Open("orwp");
            using var lavaBytes = Open("orla", "-lava-fall");
            var walk = new LogicalRoomWalk(GroundWalking.Read(walkBytes, game), OverworldEdges.Read(edgesBytes, game),
                WarpCatalog.Read(warpBytes, game), _ => null, ground, RoomTileState.CellCenter(start));
            walk.EnableGroundEffects(initialFacing: 0);
            walk.EnableLavaFall(LavaFallTiming.Read(lavaBytes, game));

            using var buffer = new MemoryStream();
            using var trace = new BinaryWriter(buffer);
            for (var tick = 1; tick <= 110; tick++)
            {
                walk.Tick(tick <= 30 || tick is >= 100 and <= 104 ? DPad.Up : DPad.None);
                var phase = (byte)walk.LavaPhase;
                if (phase != (tick < 15 || tick >= 58 ? 0 : tick < 40 ? 1 : tick < 42 ? 2 : 3))
                    throw new InvalidDataException($"{game} {address} lava stage differs on update {tick}: {phase}, position={walk.Position}.");
                if (walk.Vitality.Health != (tick < 42 ? 12 : 10))
                    throw new InvalidDataException($"{game} {address} lava health differs on update {tick}.");
                trace.Write(phase);
                trace.Write((byte)walk.Vitality.Health);
                trace.Write((byte)walk.Vitality.Invulnerability);
                trace.Write(walk.Position.Y);
                trace.Write(walk.Position.X);
            }
            var hash = Convert.ToHexString(SHA256.HashData(buffer.ToArray())).ToLowerInvariant();
            if (hash != expected)
                throw new InvalidDataException($"{game} {address} native lava trace differs: {hash}.");

            Stream Open(string extension, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + extension));
        }
    }
}

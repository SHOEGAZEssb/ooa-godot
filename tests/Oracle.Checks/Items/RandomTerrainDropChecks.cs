using System.Security.Cryptography;
using Oracle.Core;

internal static class RandomTerrainDropChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Ages;
        var address = new LayoutAddress(0, 0x06);
        using var pack = Open(".orat");
        var selected = RoomTilesetCatalog.Read(pack, game).AgesRoom(address.Group, address.Index);
        using var layouts = Open(".orly");
        var layout = LayoutPack.Read(layouts, game).Get(selected.Layout);
        using var metatiles = Open($"-metatiles-{MetatileProperties.Key(selected)}.ormt");
        var props = MetatileProperties.Read(metatiles, game, selected);
        var (collision, terrain) = props.Compose(layout, false);
        var ground = new LogicalRoomGround(address, selected.Tileset, collision, terrain);
        using var walking = Open(".orwk");
        using var edges = Open(".orst");
        using var warps = Open(".orwp");
        using var sword = Open("-link-swing.orsw");
        using var breakable = Open(".orbk");
        using var dropPack = Open(".orir");
        var movement = GroundWalking.Read(walking, game);
        var movementEdges = OverworldEdges.Read(edges, game);
        var warpCatalog = WarpCatalog.Read(warps, game);
        var artwork = LinkSwordArtwork.Read(sword, game);
        var rules = ItemDropRules.Read(dropPack, game);
        var cuts = new SwordTerrainCuts(BreakableTiles.Read(breakable, game), layout, props, selected.CollisionIndex);
        VerifyRoll(0x011a, "1838DE42A3CC11EE83D0710128D497CACE13E58BD47BD3FE2D6DF4FC341C3435", collect: true);
        VerifyRoll(0x715a, "30F95CC2838418C5D8F9AE75AA2141ACE9E0B286F6DF88DA763D0808E8123CE2", collect: false);

        void VerifyRoll(ushort seed, string expected, bool collect)
        {
            var random = new OracleRandom(seed);
            var walk = new LogicalRoomWalk(movement, movementEdges, warpCatalog, _ => ground, ground, new(0x2800, 0x2800));
            walk.EnableGroundEffects(initialFacing: 1);
            walk.EnableSword(artwork, initialFacing: 1);
            walk.Inventory.Grant(InventoryItem.Sword, 1);
            walk.EnableSwordTerrain(_ => cuts);
            walk.EnableGroundHeartDrops();
            walk.EnableTerrainDropRules(rules, random);
            walk.Vitality.QueueHit(new(0xf0, 0, 0, 0, EnemyContact.Body));

            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            for (var tick = 1; tick <= 34; tick++)
            {
                walk.Tick(DPad.None, tick == 1 ? ItemButtons.B : ItemButtons.None);
                if (tick < 7)
                {
                    if (random.State != seed || walk.ChangedTiles.Count != 0 || walk.GroundDrops.Any())
                        throw new InvalidDataException("The tile or drop roll advanced before the original strike.");
                    continue;
                }

                writer.Write(walk.ChangedTiles.GetValueOrDefault(0x23, (byte)0xc5));
                writer.Write(random.State);
                if (walk.GroundDrops.SingleOrDefault() is not { } drop)
                    writer.Write(new byte[9]);
                else
                {
                    if (drop.Kind != 1 || drop.Slot != 0 || drop.Position != new WalkingPosition(0x3800, 0x2800))
                        throw new InvalidDataException("The rolled heart was not allocated at its native cell.");
                    writer.Write((byte)1);
                    writer.Write(drop.State);
                    writer.Write(drop.Countdown);
                    writer.Write(drop.Z);
                    writer.Write(drop.SpeedZ);
                    writer.Write(drop.OamMode);
                    // An allocated but uninitialized native part has no collision until its next update.
                    writer.Write((byte)(drop.State == 0 ? 0 : drop.CanCollect ? 0x81 : 1));
                }
            }

            var actual = Convert.ToHexString(SHA256.HashData(trace.ToArray()));
            if (actual != expected)
                throw new InvalidDataException($"Native cut roll at seed {seed:x4} differs: {actual}.");
            if (!collect)
                return;
            for (var step = 0; step < 120 && walk.Vitality.Health == 4; step++)
                walk.Tick(DPad.Right);
            if (walk.Vitality.Health != 8 || walk.GroundDrops.Any())
                throw new InvalidDataException("The rolled heart did not use the same pickup as a fixed heart.");
        }

        Stream Open(string suffix) => File.OpenRead(Path.Combine(directory, "ages" + suffix));
    }
}

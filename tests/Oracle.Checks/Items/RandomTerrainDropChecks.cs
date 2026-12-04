using System.Security.Cryptography;
using Oracle.Core;

internal static class RandomTerrainDropChecks
{
    internal static void Verify(string directory)
    {
        Verify(directory, Game.Ages, 0x06, 0x22, 0x23, 0xc5);
        Verify(directory, Game.Seasons, 0x68, 0x53, 0x54, 0xc4);
    }

    private static void Verify(string directory, Game game, byte index, byte start, byte cut, byte initial)
    {
        var address = new LayoutAddress(0, index);
        using var pack = Open(".orat");
        var rooms = RoomTilesetCatalog.Read(pack, game);
        var selected = game == Game.Ages ? rooms.AgesRoom(0, index) : rooms.SeasonsRoom(0, index, Season.Spring);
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
        if (game == Game.Ages)
        {
            VerifyRoll(0x011a, "1838DE42A3CC11EE83D0710128D497CACE13E58BD47BD3FE2D6DF4FC341C3435", kind: 1);
            VerifyRoll(0x715a, "30F95CC2838418C5D8F9AE75AA2141ACE9E0B286F6DF88DA763D0808E8123CE2", kind: null);
            VerifyRoll(0x0100, "EA3B4CDE54730270C4AF6D7332CDB4B8FBF22C6FEFBD79F330D15C2C60D5E4B8", kind: 2);
            VerifyRoll(0x0163, "FB8CDEBB87488B58748A8CF98ACBA646AEAB9AC86872D84465CCC75D0D7D77AD", kind: 3);
        }
        else
        {
            VerifyRoll(0x0100, "EA0457D505225EBE5872606CBF6B375EF9FEEEDAD85262823592D1020734D2CD", kind: 2);
            VerifyRoll(0x0163, "FAF42C3D3337647F1031629B25E3B023EFD2E7F99F8AA89C2A25DE5961731317", kind: 3);
        }
        VerifyArt("one", kind: 2, "3F70E4A5BD2F6D0A19345C237F587363A9086940C43F0F726791429FCD7DFC47");
        VerifyArt("five", kind: 3, "27F3BBAC45E572F5AD93E694056FAA696099A75185F7F26477F26A7683F4848D");

        void VerifyRoll(ushort seed, string expected, byte? kind)
        {
            var random = new OracleRandom(seed);
            var walk = new LogicalRoomWalk(movement, movementEdges, warpCatalog, _ => ground, ground, Center(start));
            walk.EnableGroundEffects(initialFacing: 1);
            walk.EnableSword(artwork, initialFacing: 1);
            walk.Inventory.Grant(InventoryItem.Sword, 1);
            walk.EnableSwordTerrain(_ => cuts);
            walk.EnableGroundItemDrop(1);
            walk.EnableGroundItemDrop(2);
            walk.EnableGroundItemDrop(3);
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

                writer.Write(walk.ChangedTiles.GetValueOrDefault((int)cut, initial));
                writer.Write(random.State);
                if (walk.GroundDrops.SingleOrDefault() is not { } drop)
                    writer.Write(new byte[9]);
                else
                {
                    if (drop.Kind != kind || drop.Slot != 0 || drop.Position != Center(cut))
                        throw new InvalidDataException("The rolled item was not allocated at its native cell.");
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
            if (kind is null)
                return;
            for (var step = 0; step < 120 && walk.GroundDrops.Any(); step++)
                walk.Tick(DPad.Right);
            var expectedHealth = kind == 1 ? 8 : 4;
            var expectedRupees = kind == 2 ? 1 : kind == 3 ? 5 : 0;
            if (walk.Vitality.Health != expectedHealth || walk.Rupees != expectedRupees || walk.GroundDrops.Any())
                throw new InvalidDataException($"{game} collected kind {kind} disagrees with the original health/wallet payout.");
        }

        void VerifyArt(string variant, byte kind, string expected)
        {
            using var art = Open($"-ground-rupee-{variant}.orip");
            if (Convert.ToHexString(SHA256.HashData(GroundDropArtwork.Read(art, game, kind))) != expected)
                throw new InvalidDataException($"{game} native {variant}-rupee artwork differs.");
        }

        Stream Open(string suffix) => File.OpenRead(Path.Combine(directory, game.ToString().ToLowerInvariant() + suffix));
        static WalkingPosition Center(byte cell)
            => new((ushort)(((cell & 15) * 16 + 8) << 8), (ushort)(((cell >> 4) * 16 + 8) << 8));
    }
}

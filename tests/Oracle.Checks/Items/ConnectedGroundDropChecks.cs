using System.Security.Cryptography;
using Oracle.Core;

internal static class ConnectedGroundDropChecks
{
    internal static void Verify(string directory)
    {
        Verify(directory, Game.Ages, 0x63, 0x47, 0x37, 0xc8, 0, 2, 2,
            "DBC0568D961CF8C3927FDFCA5956537EF08BEA47E05CCCAE8999E72E7A5C3C99");
        Verify(directory, Game.Seasons, 0x1d, 0x56, 0x57, 0xe5, 1, 3, 1,
            "A7BA429367A91048BAF311EF609522D582B2B468D39C3EF37C46DB0930DECD51");
    }

    private static void Verify(string directory, Game game, byte index, byte start, byte cut, byte metatile,
        int facing, int producers, byte killedSlot, string expectedHash)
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
        using var objectPack = Open(".orob");
        using var motionPack = Open(".orfl");
        using var art = Open("-ground-heart.orip");

        var walk = new LogicalRoomWalk(GroundWalking.Read(walking, game), OverworldEdges.Read(edges, game),
            WarpCatalog.Read(warps, game), _ => ground, ground, Center(start));
        walk.EnableGroundEffects(initialFacing: facing);
        walk.EnableSword(LinkSwordArtwork.Read(sword, game), initialFacing: facing);
        walk.Inventory.Grant(InventoryItem.Sword, 1);
        var cuts = new SwordTerrainCuts(BreakableTiles.Read(breakable, game), layout, props, selected.CollisionIndex);
        walk.EnableSwordTerrain(_ => cuts);
        var objects = RoomObjectCatalog.Read(objectPack, game);
        var motion = ActorMotion.Read(motionPack, game);
        RoomEnemyActors Admit(LogicalRoomGround room, ScreenEdge? direction, byte dropped) =>
            RoomEnemyActors.Admit(room.Address, objects.Select(room.Address.Group, room.Address.Index), motion,
                room.Collision, new(0x1234), direction, defeated: dropped,
                metatileAt: tile => walk.ChangedTiles.TryGetValue(tile, out var changed)
                    ? changed : layout.TileAt(tile & 15, tile >> 4));
        walk.EnableEnemies(Admit, default);
        if (walk.Enemies is not { EnemyCount: 0 } enemies || enemies.TileDropProducers.Count != producers ||
            enemies.TileDropProducers.Any(producer => producer.Kind != 1))
            throw new InvalidDataException($"{game} native uncounted heart producer admission differs.");
        walk.EnableGroundItemDrop(1);
        walk.Vitality.QueueHit(new(0xf0, 0, 0, 0, EnemyContact.Body));

        using var trace = new MemoryStream();
        using var writer = new BinaryWriter(trace);
        for (var tick = 1; tick <= 34; tick++)
        {
            walk.Tick(DPad.None, tick == 1 ? ItemButtons.B : ItemButtons.None);
            writer.Write(walk.ChangedTiles.GetValueOrDefault((int)cut, metatile));
            writer.Write((byte)walk.Vitality.Health);
            if (walk.GroundDrops.SingleOrDefault() is not { } drop)
                writer.Write(new byte[9]);
            else
            {
                writer.Write((byte)1);
                writer.Write(drop.State);
                writer.Write(drop.Countdown);
                writer.Write(drop.Z);
                writer.Write(drop.SpeedZ);
                writer.Write(drop.OamMode);
                writer.Write((byte)(drop.CanCollect ? 0x81 : 1));
            }
        }

        // Projection of the connected native tool trace before moving into the heart.
        var hash = Convert.ToHexString(SHA256.HashData(trace.ToArray()));
        if (hash != expectedHash)
            throw new InvalidDataException($"{game} native cut-to-heart trace differs: {hash} ({Convert.ToHexString(trace.ToArray())}).");
        var heart = walk.GroundDrops.Single();
        var remembered = enemies.TileDropProducers.Single(producer => producer.RememberDefeat);
        if (heart.Slot != 0 || heart.Position != Center(cut) || remembered.RoomSlot != killedSlot ||
            Admit(ground, null, (byte)(1 << remembered.RoomSlot)).TileDropProducers.Count != producers - 1)
            throw new InvalidDataException("A fresh cut did not allocate and remember the one native producer.");

        for (var tick = 0; tick < 120 && walk.Vitality.Health == 4; tick++)
            walk.Tick(facing == 0 ? DPad.Up : DPad.Right);
        if (walk.Vitality.Health != 8 || walk.GroundDrops.Any())
            throw new InvalidDataException("Walking toward the native dropped heart did not restore its original health amount.");
        var pixels = GroundDropArtwork.Read(art, game, kind: 1);
        if (Convert.ToHexString(SHA256.HashData(pixels)) != "BD7C5E191C1E38C57A65A5E6582FFFDDE32AEE1FECEA3E27E526DFDA41FEA0EA")
            throw new InvalidDataException("Native heart pixels differ.");

        Stream Open(string suffix) => File.OpenRead(Path.Combine(directory, game.ToString().ToLowerInvariant() + suffix));
        static WalkingPosition Center(byte cell)
            => new((ushort)(((cell & 15) * 16 + 8) << 8), (ushort)(((cell >> 4) * 16 + 8) << 8));
    }
}

using System.Security.Cryptography;
using Oracle.Core;

internal static class ConnectedGroundDropChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Seasons;
        var address = new LayoutAddress(0, 0x1d);
        using var pack = Open(".orat");
        var selected = RoomTilesetCatalog.Read(pack, game).SeasonsRoom(address.Group, address.Index, Season.Spring);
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
            WarpCatalog.Read(warps, game), _ => ground, ground, new(0x6800, 0x5800));
        walk.EnableGroundEffects(initialFacing: 1);
        walk.EnableSword(LinkSwordArtwork.Read(sword, game), initialFacing: 1);
        walk.Inventory.Grant(InventoryItem.Sword, 1);
        var cuts = new SwordTerrainCuts(BreakableTiles.Read(breakable, game), layout, props, selected.CollisionIndex);
        walk.EnableSwordTerrain(_ => cuts);
        var objects = RoomObjectCatalog.Read(objectPack, game);
        var motion = ActorMotion.Read(motionPack, game);
        walk.EnableEnemies((room, direction, dropped) => RoomEnemyActors.Admit(room.Address,
            objects.Select(room.Address.Group, room.Address.Index), motion, room.Collision, new(0x1234), direction,
            defeated: dropped, metatileAt: tile => walk.ChangedTiles.TryGetValue(tile, out var changed)
                ? changed : layout.TileAt(tile & 15, tile >> 4)), default);
        walk.EnableGroundHeartDrops();
        walk.Vitality.QueueHit(new(0xf0, 0, 0, 0, EnemyContact.Body));

        using var trace = new MemoryStream();
        using var writer = new BinaryWriter(trace);
        for (var tick = 1; tick <= 34; tick++)
        {
            walk.Tick(DPad.None, tick == 1 ? ItemButtons.B : ItemButtons.None);
            writer.Write(walk.ChangedTiles.GetValueOrDefault(0x57, (byte)0xe5));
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
        if (hash != "A7BA429367A91048BAF311EF609522D582B2B468D39C3EF37C46DB0930DECD51")
            throw new InvalidDataException($"Native cut-to-heart trace differs: {hash} ({Convert.ToHexString(trace.ToArray())}).");
        var heart = walk.GroundDrops.Single();
        if (heart is not { Slot: 0, Position: { X: 0x7800, Y: 0x5800 } } ||
            walk.Enemies?.TileDropProducers.Count(producer => producer.RememberDefeat) != 1)
            throw new InvalidDataException("A fresh cut did not allocate and remember the one native producer.");

        for (var tick = 0; tick < 120 && walk.Vitality.Health == 4; tick++)
            walk.Tick(DPad.Right);
        if (walk.Vitality.Health != 8 || walk.GroundDrops.Any())
            throw new InvalidDataException("Walking toward the native dropped heart did not restore its original health amount.");
        var pixels = GroundHeartArtwork.Read(art, game);
        if (Convert.ToHexString(SHA256.HashData(pixels)) != "BD7C5E191C1E38C57A65A5E6582FFFDDE32AEE1FECEA3E27E526DFDA41FEA0EA")
            throw new InvalidDataException("Native heart pixels differ.");

        Stream Open(string suffix) => File.OpenRead(Path.Combine(directory, "seasons" + suffix));
    }
}

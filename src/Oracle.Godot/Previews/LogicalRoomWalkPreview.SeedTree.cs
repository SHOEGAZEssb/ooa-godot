using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private Texture2D? _emberTreeSeedArt;
    internal bool HasSeedTree => _walk.TreeSeeds.Count != 0;

    internal void EquipFixtureSeedSatchel()
    {
        _walk.Inventory.Grant(InventoryItem.SeedSatchel, 1);
        _walk.SetEmberSeeds(3);
    }

    internal void EnableImportedSeedTrees(SeedTreeRules rules, ActorMotion motion, RoomObjectCatalog objects,
        byte mode, Stream artwork)
    {
        Span<byte> header = stackalloc byte[6];
        artwork.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORUV\x01"u8) || header[5] != (byte)_game)
            throw new InvalidDataException("Invalid Ember tree artwork.");
        const int size = 24;
        var pixels = new byte[size * size * 4];
        artwork.ReadExactly(pixels);
        if (artwork.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the Ember tree artwork.");
        _emberTreeSeedArt = Texture(pixels, size);
        _walk.EnableSeedTrees(rules, motion, objects, address => _admit(address)?.Layout, mode);
    }

    private void ObserveSeedTree(int previousSeeds, int hanging)
    {
        if (hanging > _walk.TreeSeeds.Count(seed => seed.Phase == TreeSeedPhase.Hanging) &&
            _walk.TreeSeeds.Any(seed => seed.Phase == TreeSeedPhase.Falling))
            GD.Print($"LOGICAL_ROOM_EMBER_SEEDS_FALLING {_game} {_walk.Room.Address} frame={_walk.Frame}");
        if (HasSeedTree && _walk.EmberSeeds > previousSeeds)
            GD.Print($"LOGICAL_ROOM_EMBER_HARVEST {_game} {_walk.Room.Address} " +
                $"stock={_walk.EmberSeeds} frame={_walk.Frame} remaining={_walk.TreeSeeds.Count(seed => seed.Phase != TreeSeedPhase.Gone)}");
    }

    private string? SeedTreeControls() => HasSeedTree ? $"X: swing the sword · Ember Seeds: {_walk.EmberSeeds}" : null;

    private void DrawSeedTree(Vector2 origin, Action<Texture2D, Vector2> draw)
    {
        if (_walk.Scrolling is not null || _emberTreeSeedArt is not { } art)
            return;
        foreach (var seed in _walk.TreeSeeds)
            if (seed.Phase != TreeSeedPhase.Gone)
                draw(art, origin + new Vector2(seed.Position.X >> 8, (seed.Position.Y >> 8) + (seed.Z >> 8)) - art.GetSize() / 2);
    }
}

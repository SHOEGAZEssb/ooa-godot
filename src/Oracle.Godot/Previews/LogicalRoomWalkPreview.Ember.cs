using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private Texture2D[] _emberPoses = [];

    private byte? _fixtureLastTorch;

    internal void EnableImportedTorches(RoomObjectCatalog objects, byte mode)
        => _walk.EnableTorches((room, tiles) => _admit(room.Address) is { } visual
            ? RoomTorches.Admit(visual.Layout, tiles, visual.Metatiles, objects.Select(room.Address.Group, room.Address.Index, mode))
            : null);

    internal void SetTorchRevealFixture(byte[] targets)
    {
        foreach (var tile in targets[..^1])
            LightFixtureTorch(tile);
        _fixtureLastTorch = targets[^1];
    }

    private void LightFixtureTorch(byte tile)
    {
        if (!_walk.TryLightTorch(tile))
            throw new InvalidDataException($"No unlit torch at ${tile:x2} in {_walk.Room.Address}.");
    }

    private void TickTorchRevealFixture()
    {
        if (_fixtureLastTorch is not byte tile || _walk.Frame != 11)
            return;
        LightFixtureTorch(tile);
        _fixtureLastTorch = null;
        GD.Print($"LOGICAL_ROOM_TORCH_FIXTURE {_game} {_walk.Room.Address} lit={_walk.LitTorchCount} frame={_walk.Frame + 1}");
    }

    internal void EnableImportedEmberSeeds(EmberSeedRules rules, ActorMotion motion, EmberSeedArtwork artwork)
    {
        _emberPoses = new[] { false, true }.Select(flame =>
        {
            using var image = Image.CreateFromData(EmberSeedArtwork.Size, EmberSeedArtwork.Size, false, Image.Format.Rgba8, artwork.Pose(flame));
            return (Texture2D)ImageTexture.CreateFromImage(image);
        }).ToArray();
        _walk.EnableEmberSeeds(rules, motion);
    }

    internal void EnableImportedRangedSeeds(RangedEmberRules rules)
        => _walk.EnableRangedSeeds(rules, room => _admit(room.Address) is { } visual
            ? new(visual.Layout, visual.CollisionIndex) : null);

    internal void EquipFixtureRangedSeeds(int count)
    {
        _walk.Inventory.Grant(_walk.RangedSeedLauncher, 1);
        _walk.SetEmberSeeds(count);
    }

    private void DrawEmber(Vector2 origin, Action<Texture2D, Vector2> draw)
    {
        if (_walk.Scrolling is not null || _emberPoses.Length == 0)
            return;
        if (_walk.Ember is { } thrown)
            DrawSeed(thrown.Position, thrown.Z, thrown.Burning);
        if (_walk.RangedSeed is { } fired)
            DrawSeed(fired.Position, fired.Z, fired.Burning);

        void DrawSeed(WalkingPosition position, short z, bool burning)
        {
            var art = _emberPoses[burning ? 1 : 0];
            var point = origin + new Vector2(position.X >> 8, (position.Y >> 8) + (z >> 8));
            draw(art, point - art.GetSize() / 2);
        }
    }

    internal void EquipFixtureEmberSeeds()
    {
        _walk.Inventory.Grant(InventoryItem.SeedSatchel, 1);
        _walk.SetEmberSeeds(2);
    }
}

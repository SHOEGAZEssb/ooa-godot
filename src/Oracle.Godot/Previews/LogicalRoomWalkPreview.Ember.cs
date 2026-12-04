using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private Texture2D[] _emberPoses = [];

    internal void EnableImportedEmberSeeds(RoomObjectCatalog objects, EmberSeedRules rules, ActorMotion motion,
        EmberSeedArtwork artwork, byte mode)
    {
        _emberPoses = new[] { false, true }.Select(flame =>
        {
            using var image = Image.CreateFromData(EmberSeedArtwork.Size, EmberSeedArtwork.Size, false, Image.Format.Rgba8, artwork.Pose(flame));
            return (Texture2D)ImageTexture.CreateFromImage(image);
        }).ToArray();
        _walk.EnableEmberSeeds(rules, motion, (room, tiles) => _admit(room.Address) is { } visual
            ? RoomTorches.Admit(visual.Layout, tiles, visual.Metatiles, objects.Select(room.Address.Group, room.Address.Index, mode))
            : null);
    }

    internal void EquipFixtureEmberSeeds()
    {
        _walk.Inventory.Grant(InventoryItem.SeedSatchel, 1);
        _walk.SetEmberSeeds(2);
    }
}

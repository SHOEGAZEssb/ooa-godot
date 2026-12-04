using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private Texture2D[] _gashaChoices = [];
    private Texture2D? _gashaNut;

    internal void EnableImportedGashaSoil(RoomObjectCatalog objects, byte mode, NativeChoicePrompt choice, NativeTextbox noSeeds, GashaGrowthRules? growth)
        => _walk.EnableGashaPlanting(objects, mode, room => _admit(room.Address) is { } visual
            ? new(visual.Layout, visual.CollisionIndex, visual.Metatiles) : null, choice, noSeeds, growth);

    internal void EnableGashaNutArtwork(GashaNutArtwork artwork)
    {
        using var pixels = Image.CreateFromData(GashaNutArtwork.Size, GashaNutArtwork.Size, false,
            Image.Format.Rgba8, artwork.Pixels.ToArray());
        _gashaNut = ImageTexture.CreateFromImage(pixels);
    }

    private void DrawGashaNuts(Vector2 origin, Action<Texture2D, Vector2> draw)
    {
        if (_gashaNut is not { } texture || _walk.Scrolling is not null || _walk.InSideView)
            return;
        foreach (var nut in _walk.GashaNuts)
        {
            var point = new Vector2(nut.Position.X >> 8, nut.Position.Y >> 8);
            draw(texture, origin + point - texture.GetSize() / 2);
        }
    }

    internal void SeedGashaFixture(byte stock) => _walk.Inventory.AddGashaSeeds(stock);

    internal void SeedGashaGrowthFixture(int plot, byte kills)
    {
        Span<byte> counters = stackalloc byte[16];
        counters.Clear();
        counters[plot] = kills;
        _walk.RestoreGashaPlots((ushort)(1 << plot), counters);
    }

    private bool DrawGashaChoice(RoomCamera camera, Action<Texture2D, Vector2> draw)
    {
        if (_walk.GashaPrompt is not { } prompt || !prompt.IsChoosing && prompt.CloseFrames == 0)
            return false;
        var index = prompt.AcceptSelected ? 0 : 1;
        if (_gashaChoices.Length == 0)
            _gashaChoices = new Texture2D[2];
        if (_gashaChoices[index] is not { } image)
        {
            using var pixels = Image.CreateFromData(NativeTextbox.Width, NativeTextbox.Height, false,
                Image.Format.Rgb8, prompt.SelectionRgb.ToArray());
            _gashaChoices[index] = image = ImageTexture.CreateFromImage(pixels);
        }
        var top = unchecked((byte)((_walk.Position.Y >> 8) - camera.Y - 16)) < 0x48 ? 80 : 8;
        draw(image, new Vector2(8 + GridOffset(camera.X), top + GridOffset(camera.Y)));
        return true;
    }
}

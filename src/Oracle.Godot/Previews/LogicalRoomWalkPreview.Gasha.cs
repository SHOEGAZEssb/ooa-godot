using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private Texture2D[] _gashaChoices = [];
    private Texture2D? _gashaNut;
    private Texture2D? _gashaHoldPose;
    private Texture2D?[] _gashaPrizes = [];
    private GashaHarvestArtwork? _gashaHarvestArt;
    private readonly Dictionary<(TilesetAtlas Atlas, byte Variant, int Frame), Texture2D> _gashaShrink = [];

    internal void EnableImportedGashaSoil(RoomObjectCatalog objects, byte mode, NativeChoicePrompt choice, NativeTextbox noSeeds, GashaGrowthRules? growth)
        => _walk.EnableGashaPlanting(objects, mode, room => _admit(room.Address) is { } visual
            ? new(visual.Layout, visual.CollisionIndex, visual.Metatiles) : null, choice, noSeeds, growth);

    internal void EnableGashaNutArtwork(GashaNutArtwork artwork)
    {
        using var pixels = Image.CreateFromData(GashaNutArtwork.Size, GashaNutArtwork.Size, false,
            Image.Format.Rgba8, artwork.Pixels.ToArray());
        _gashaNut = ImageTexture.CreateFromImage(pixels);
    }

    internal void EnableImportedGashaHarvest(GashaHarvestRules rules, ActorMotion motion,
        GashaHarvestArtwork artwork, NativeTextbox pickup, IReadOnlyDictionary<ushort, NativeTextbox> rewards,
        IReadOnlyList<NativeTextbox> heartTexts, HeartPieceAwardTiming? heartTiming)
    {
        _walk.EnableGashaHarvest(rules, motion, _roomRandom, pickup, rewards, heartTexts, heartTiming);
        _gashaHarvestArt = artwork;
        _gashaHoldPose = Texture(artwork.Link);
        var ring = Texture(artwork.Reward(1));
        _gashaPrizes = Enumerable.Range(0, 10).Select(index => index is >= 1 and <= 5 ? ring
            : artwork.HasLaterRewards ? Texture(artwork.Reward(index)) : null).ToArray();

        static Texture2D Texture(ReadOnlySpan<byte> rgba)
        {
            using var image = Image.CreateFromData(GashaHarvestArtwork.Size, GashaHarvestArtwork.Size, false,
                Image.Format.Rgba8, rgba.ToArray());
            return ImageTexture.CreateFromImage(image);
        }
    }

    private void DrawGashaTreeShrink(TilesetAtlas atlas, Vector2 origin, Action<Texture2D, Vector2> draw)
    {
        if (_gashaHarvestArt is not { } art || _walk.GashaTreeShrink is not { } shrink)
            return;
        var frame = art.ShrinkFrame(shrink.Variant, shrink.Age);
        var key = (atlas, shrink.Variant, frame);
        if (!_gashaShrink.TryGetValue(key, out var texture))
        {
            using var image = Image.CreateFromData(GashaHarvestArtwork.TreeSize, GashaHarvestArtwork.TreeSize, false,
                Image.Format.Rgb8, atlas.RenderPaletteIndices(art.ShrinkPixels(shrink.Variant, frame)));
            _gashaShrink.Add(key, texture = ImageTexture.CreateFromImage(image));
        }
        draw(texture, origin + new Vector2(shrink.Origin.X >> 8, shrink.Origin.Y >> 8));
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
        if (_walk.FlyingGashaNut is { } flying)
        {
            var point = new Vector2(flying.Position.X >> 8, (flying.Position.Y >> 8) + (flying.Z >> 8));
            draw(texture, origin + point - texture.GetSize() / 2);
        }
    }

    private void DrawGashaHeldPrize(Vector2 origin, Action<Texture2D, Vector2> draw)
    {
        if (_walk.HeldGashaPrize is not byte prize || _gashaPrizes[prize] is not { } ring)
            return;
        var point = new Vector2(_walk.Position.X >> 8, (_walk.Position.Y >> 8) - 13);
        draw(ring, origin + point - ring.GetSize() / 2);
    }

    internal void SeedGashaRepeatFixture(ushort maturity) => _walk.RestoreGashaRewardState(true, maturity);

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

using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private const byte LegacyStoneMetatile = 0x15;
    private BraceletVisual? _braceletArt;
    private LiftedTileVisual? _liftedTileArt;
    private bool BraceletEquipped => _walk.Inventory.Level(InventoryItem.Bracelet) > 0;

    internal void EnableImportedBracelet(LinkWalkSprite link, BreakableTiles rules, BraceletArtwork? artwork, LiftedTileArtwork? tileArtwork)
    {
        _walk.EnableBracelet(link, rules, room => _admit(room.Address) is { } visual
            ? new(visual.Layout, visual.CollisionIndex, visual.Metatiles) : null);
        _braceletArt = artwork is null ? null : new(artwork);
        _liftedTileArt = tileArtwork is null ? null : new(tileArtwork);
    }

    internal void EquipFixtureBracelet() => _walk.Inventory.Grant(InventoryItem.Bracelet, 1);

    private Texture2D? BraceletPose()
    {
        var held = _walk.HeldBraceletMetatile ?? _walk.GrippedBraceletMetatile;
        if (_liftedTileArt is { } visual && held == visual.Metatile)
            return _walk.BraceletStage switch
            {
                BraceletStage.Grabbing or BraceletStage.Lifting => visual.Lift[_walk.BraceletLiftPose],
                BraceletStage.Carrying when _walk.Facing == 2 => visual.HoldingSouth,
                _ => null,
            };
        return (held ?? _walk.ThrownBraceletMetatile) == LegacyStoneMetatile ? _braceletArt?.PoseFor(_walk) : null;
    }

    private void DrawBraceletObjects(Vector2 origin, Vector2 linkPosition, bool combinedPose, Action<Texture2D, Vector2> draw)
    {
        if (_liftedTileArt is { } held && _walk.HeldBraceletMetatile == held.Metatile && !combinedPose)
            Draw(held.Tile, linkPosition + new Vector2(0, _walk.BraceletStoneHeight));

        var thrown = _walk.ThrownBraceletMetatile;
        var tile = _liftedTileArt is { } candidate && thrown == candidate.Metatile ? candidate : null;
        var stone = thrown == LegacyStoneMetatile ? _braceletArt : null;
        if (_walk.ThrownStone is { } flying && (tile?.Tile ?? stone?.Stone) is { } flyingArt)
            Draw(flyingArt, new(flying.Position.X >> 8, (flying.Position.Y >> 8) + (flying.Z >> 8)));

        if (_walk.StoneDebris is { } impact && (tile?.Debris ?? stone?.Debris) is { } debrisArt)
            Draw(debrisArt[_walk.StoneDebrisFrame], new(impact.X, impact.Y));

        void Draw(Texture2D art, Vector2 point) => draw(art, origin + point - art.GetSize() / 2);
    }

    private static Texture2D Texture(ReadOnlySpan<byte> rgba, int size)
    {
        using var image = Image.CreateFromData(size, size, false, Image.Format.Rgba8, rgba.ToArray());
        return ImageTexture.CreateFromImage(image);
    }

    private sealed class LiftedTileVisual(LiftedTileArtwork artwork)
    {
        internal byte Metatile => artwork.Metatile;
        internal Texture2D[] Lift { get; } = Enumerable.Range(0, BraceletArtwork.LiftFrames)
            .Select(frame => Texture(artwork.Lift(frame), LiftedTileArtwork.Size)).ToArray();
        internal Texture2D HoldingSouth { get; } = Texture(artwork.HoldingSouth, LiftedTileArtwork.Size);
        internal Texture2D Tile { get; } = Texture(artwork.Tile, LiftedTileArtwork.Size);
        internal Texture2D[] Debris { get; } = Enumerable.Range(0, BraceletArtwork.DebrisFrames)
            .Select(frame => Texture(artwork.Debris(frame), LiftedTileArtwork.Size)).ToArray();
    }

    private sealed class BraceletVisual(BraceletArtwork artwork)
    {
        private readonly Texture2D[] _lift = Enumerable.Range(0, BraceletArtwork.LiftFrames)
            .Select(frame => Texture(artwork.Lift(frame))).ToArray();
        private readonly Texture2D[] _carry = Enumerable.Range(0, 4 * BraceletArtwork.CarryFrames)
            .Select(index => Texture(artwork.Carry(index / BraceletArtwork.CarryFrames, index % BraceletArtwork.CarryFrames))).ToArray();
        private readonly Texture2D[] _throw = Enumerable.Range(0, 4 * BraceletArtwork.ThrowFrames)
            .Select(index => Texture(artwork.Throw(index / BraceletArtwork.ThrowFrames, index % BraceletArtwork.ThrowFrames))).ToArray();
        internal Texture2D Stone { get; } = Texture(artwork.Stone);
        internal Texture2D[] Debris { get; } = Enumerable.Range(0, BraceletArtwork.DebrisFrames)
            .Select(frame => Texture(artwork.Debris(frame))).ToArray();

        internal Texture2D? PoseFor(LogicalRoomWalk walk)
        {
            if (walk.BraceletThrowFrame is { } throwFrame)
                return _throw[walk.Facing * BraceletArtwork.ThrowFrames + throwFrame];
            return walk.BraceletStage switch
            {
                BraceletStage.Grabbing or BraceletStage.Lifting => _lift[walk.BraceletLiftPose],
                BraceletStage.Carrying => _carry[walk.Facing * BraceletArtwork.CarryFrames + walk.BraceletWalkFrame],
                _ => null,
            };
        }

        private static Texture2D Texture(ReadOnlySpan<byte> rgba)
        {
            using var image = Image.CreateFromData(BraceletArtwork.Size, BraceletArtwork.Size, false, Image.Format.Rgba8, rgba.ToArray());
            return ImageTexture.CreateFromImage(image);
        }
    }
}

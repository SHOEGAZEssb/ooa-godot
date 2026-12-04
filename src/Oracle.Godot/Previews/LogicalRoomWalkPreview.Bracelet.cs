using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private BraceletVisual? _braceletArt;

    internal void EquipFixtureBracelet(LinkWalkSprite link, BreakableTiles rules, BraceletArtwork artwork)
    {
        _walk.EnableBracelet(link, rules, room => _admit(room.Address) is { } visual
            ? new(visual.Layout, visual.CollisionIndex, visual.Metatiles) : null);
        _walk.Inventory.Grant(InventoryItem.Bracelet, 1);
        _braceletArt = new BraceletVisual(artwork);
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

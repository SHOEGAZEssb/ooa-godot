using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private Texture2D? _treasureSourceSprite, _treasureSourceHeld, _treasureSourceHoldPose;
    private readonly Dictionary<ushort, NativeTextbox> _treasureSourceTexts = new();

    internal void EnableImportedTreasureSources(RoomObjectCatalog objects, byte mode,
        Stream sourceSprite, Stream heldSprite, Stream heldPose, Func<ushort, NativeTextbox?> text)
    {
        const int spriteSize = TreasureArtwork.Size;
        using var buffer = new BinaryReader(sourceSprite, System.Text.Encoding.UTF8, leaveOpen: true);
        var pixels = buffer.ReadBytes(spriteSize * spriteSize * 4);
        if (pixels.Length != spriteSize * spriteSize * 4 || sourceSprite.ReadByte() != -1)
            throw new InvalidDataException("Invalid treasure source sprite.");
        ushort[] lines = _game == Game.Ages ? [0x0431] : [0x0431, 0x3400, 0x3401, 0x3404];
        foreach (var index in lines)
        {
            if (text(index) is not { } box)
                return;
            _treasureSourceTexts[index] = box;
        }
        _treasureSourceSprite = Texture(pixels, spriteSize);
        _treasureSourceHeld = Texture(TreasureArtwork.Read(heldSprite, 0x31), spriteSize);
        _treasureSourceHoldPose = Texture(HeldItemPose.Read(heldPose), HeldItemPose.Size);
        _walk.EnableTreasureSources(objects, mode);
    }

    internal void SeedFixtureEssence(byte ordinal) => _walk.GrantEssence(ordinal);

    internal void SeedFixtureQuestTreasure(QuestTreasure treasure) => _walk.SeedQuestTreasure(treasure);

    private void PublishTreasureSourceText()
    {
        if (_activeItemText is not null || _walk.TreasureSource?.Text is not ushort index ||
            _treasureSourceTexts.GetValueOrDefault(index) is not { } text)
            return;
        _activeItemText = text;
        text.Open();
        GD.Print($"LOGICAL_ROOM_TREASURE_SOURCE_TEXT {_game} {_walk.Room.Address} text=${index:x4} flippers={_walk.HasFlippers}");
    }

    private Texture2D? TreasureSourceHoldPose() => _walk.TreasureSource?.HeldTreasure is not null
        ? _treasureSourceHoldPose : null;

    private void DrawTreasureSource(Vector2 origin, Vector2 player, Action<Texture2D, Vector2> draw)
    {
        if (_walk.Scrolling is not null || _walk.TreasureSource is not { } source)
            return;
        if (source.Visible && _treasureSourceSprite is { } actor)
            draw(actor, origin + new Vector2(source.Actor.X, source.Actor.Y) - actor.GetSize() / 2);
        if (source.HeldTreasure is not null && _treasureSourceHeld is { } held)
            draw(held, origin + player - new Vector2(0, 14) - held.GetSize() / 2);
    }
}

using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Connected ROM proof for the ordinary key-door fixture, with the original key OBJ pixels.</summary>
internal sealed class KeyDoorReplay(byte[] frames, byte[] scrollFrames, byte[] sprite)
{
    internal const int WalkFrames = 244;
    internal const int SpriteSize = 24;
    private const int RecordSize = 16;
    internal static readonly int Duration = WalkFrames + DungeonScroll.DurationFor(ScreenEdge.Left);
    private int _sample, _scrollSample;
    internal byte[] Sprite => sprite;
    internal bool Complete => _sample == WalkFrames + 1;

    internal void VerifyTick(MakuWalk walk, MakuWarpPhase previousPhase)
    {
        if (previousPhase == MakuWarpPhase.Scrolling)
        {
            NativeDungeonScrollTrace.Verify(scrollFrames, _scrollSample++, walk);
            if (walk.Phase == MakuWarpPhase.Scrolling)
                return;
        }

        var native = frames.AsSpan(_sample++ * RecordSize, RecordSize);
        var position = NativeDungeonScrollTrace.ReadPosition(native[1..]);
        var tile = walk.Room == 0x0a ? (byte)0x50 : (byte)0x5e;
        var doors = walk.KeyDoors;
        var keyHeight = doors?.KeySprite?.Height ?? 0;
        if (walk.Room != native[0] || walk.Position != position || walk.Camera != new RoomCamera(native[5], native[6]) ||
            (walk.FlyingEnemies?.EnemyCount ?? 0) != native[7] ||
            (doors?.MetatileAt(tile) ?? walk.EnteredShutter?.Open) != native[8] || walk.MetatileCollision(tile) != native[9] ||
            (doors?.Pressure ?? 20) != native[10] ||
            walk.Vitality.Health != native[11] || walk.SmallKeys != native[12] ||
            (walk.UnlockedEdges(0x0a) & 8) != native[13] || (walk.UnlockedEdges(0x09) & 2) != native[14] ||
            keyHeight != unchecked((sbyte)native[15]))
            throw new InvalidDataException($"Native key door differs on sample {_sample}: {Convert.ToHexString(native)}, " +
                $"room ${walk.Room:x2}, Link {walk.Position}, pressure {doors?.Pressure}, keys {walk.SmallKeys}, sprite {keyHeight}.");
    }

    internal static KeyDoorReplay Read(Stream source, byte[] sharedOpenTile)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORKD\x01"u8))
            throw new InvalidDataException("Invalid ordinary key-door proof.");
        const int TileBytes = 16 * 16 * 3;
        var from = reader.ReadBytes(TileBytes);
        var to = reader.ReadBytes(TileBytes);
        if (!from.AsSpan().SequenceEqual(sharedOpenTile) || !to.AsSpan().SequenceEqual(sharedOpenTile))
            throw new InvalidDataException("The two sides of the key door must share the original open shutter tile.");
        var sprite = reader.ReadBytes(SpriteSize * SpriteSize * 4);
        var scroll = reader.ReadBytes((Duration - WalkFrames) * NativeDungeonScrollTrace.RecordSize);
        var frames = reader.ReadBytes((WalkFrames + 1) * RecordSize);
        if (sprite.Length != SpriteSize * SpriteSize * 4 ||
            scroll.Length != (Duration - WalkFrames) * NativeDungeonScrollTrace.RecordSize ||
            frames.Length != (WalkFrames + 1) * RecordSize || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid ordinary key-door proof size.");
        return new KeyDoorReplay(frames, scroll, sprite);
    }
}

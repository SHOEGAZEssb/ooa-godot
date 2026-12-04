using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Original post-reward block movement, button state, and north room arrival.</summary>
internal sealed class NorthSwitchReplay(byte[] frames, byte[] scroll, byte[] arrival)
{
    internal const int WalkFrames = 712;
    internal const int Duration = WalkFrames + DungeonScroll.Duration;
    private const int RecordSize = 40;
    private static ReadOnlySpan<byte> Tiles => [7, 0x14, 0x5e, 0x1b, 0x1c, 0x4b, 0x5b, 0x36, 0x35, 0x26, 0x16, 0x24, 0x23];
    private static ReadOnlySpan<byte> Initial => [0x78, 0x0c, 0x79, 0x19, 0xa1, 0x1a, 0xa0, 0x1b, 0xa0, 0x18, 0xa0, 0x1b, 0xa0];
    private int _sample;
    private int _scrollSample;
    internal bool Complete => _scrollSample == DungeonScroll.Duration;
    internal DPad Input => _sample >= WalkFrames ? DPad.None : (DPad)frames[_sample * RecordSize];

    internal void VerifyTick(MakuWalk walk, MakuWarpPhase previous)
    {
        if (previous == MakuWarpPhase.Scrolling)
        {
            NativeDungeonScrollTrace.Verify(scroll, _scrollSample++, walk);
            if (Complete)
            {
                var gates = walk.EnemyShutters;
                if (walk.Room != 6 || gates?.MetatileAt(0xa7) != arrival[0] || gates?.Collisions[0xa7] != arrival[1] ||
                    gates?.MetatileAt(0x8e) != arrival[2] || gates?.Collisions[0x8e] != arrival[3] ||
                    !walk.Stalfos.Select(actor => actor.Placement).SequenceEqual([new(6, 0, 0x31, 0, 0x68, 0x68), new(6, 0, 0x31, 0, 0x68, 0x98)]))
                    throw new InvalidDataException("The north room did not admit its native shutter and actor placements.");
            }
            return;
        }
        var record = frames.AsSpan(_sample++ * RecordSize, RecordSize);
        var position = NativeDungeonScrollTrace.ReadPosition(record[1..]);
        var block = NativeDungeonScrollTrace.ReadPosition(record[7..]);
        if (walk.Room != 9 || walk.Position != position || walk.Camera != new RoomCamera(record[5], record[6]) ||
            (walk.FloorBlocks?.BlockSprite ?? default) != block ||
            walk.FloorSwitches?.ActiveTriggers != record[37] || walk.Vitality.Health != record[38] ||
            walk.Rupees != (record[39] >> 4) * 10 + (record[39] & 15))
            throw new InvalidDataException($"Native north route differs at step {_sample}: Link {walk.Position} expected {position}, " +
                $"block {walk.FloorBlocks?.BlockSprite} expected {block}, triggers {walk.FloorSwitches?.ActiveTriggers} vs {record[37]}.");
        for (var index = 0; index < Tiles.Length; index++)
        {
            var tile = Tiles[index];
            var value = walk.FloorMetatile(tile, Initial[index]);
            if (value != record[11+index] || walk.MetatileCollision(tile) != record[24+index])
                throw new InvalidDataException($"Native north route differs at step {_sample}, tile ${tile:x2}: " +
                    $"got {value:x2}/{walk.MetatileCollision(tile):x2} vs {record[11+index]:x2}/{record[24+index]:x2}.");
        }
    }

    internal static NorthSwitchReplay Read(Stream source, byte[] sharedPressedTile)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORNS\x01"u8))
            throw new InvalidDataException("Invalid north switch proof.");
        var pixels = reader.ReadBytes(16 * 16 * 3);
        if (!pixels.AsSpan().SequenceEqual(sharedPressedTile))
            throw new InvalidDataException("The west and north button graphics differ.");
        var frames = reader.ReadBytes(WalkFrames * RecordSize);
        var scroll = reader.ReadBytes(DungeonScroll.Duration * NativeDungeonScrollTrace.RecordSize);
        var gates = reader.ReadBytes(4);
        if (frames.Length != WalkFrames * RecordSize || scroll.Length != DungeonScroll.Duration * NativeDungeonScrollTrace.RecordSize ||
            gates.Length != 4 || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid north switch proof size.");
        return new NorthSwitchReplay(frames, scroll, gates);
    }
}

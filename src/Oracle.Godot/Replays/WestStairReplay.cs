using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Connected ROM samples for three ordinary push blocks and the west staircase.</summary>
internal sealed class WestStairReplay(byte[] frames)
{
    internal const int Duration = 353;
    private const int RecordSize = 36;
    private int _sample;
    private static ReadOnlySpan<byte> Tiles => [7, 0x5e, 0x38, 0x39, 0x28, 0x18, 0x2a, 0x2b, 0x1a];
    private static ReadOnlySpan<byte> Initial => [0x78, 0x79, 0x19, 0xa0, 0x18, 0xa0, 0x19, 0xa2, 0x43];

    internal bool Complete => _sample == Duration;
    internal DPad Input => (DPad)frames[_sample * RecordSize];

    internal void VerifyTick(MakuWalk walk)
    {
        var native = frames.AsSpan(_sample++ * RecordSize, RecordSize);
        var position = NativeDungeonScrollTrace.ReadPosition(native[1..]);
        var block = NativeDungeonScrollTrace.ReadPosition(native[7..]);
        var stair = walk.StairReveal ?? throw new InvalidDataException("Stair producer is absent.");
        var gates = walk.TriggerShutters ?? throw new InvalidDataException("Trigger shutters are absent.");
        if (walk.Room != 9 || walk.Position != position || walk.Camera != new RoomCamera(native[5], native[6]) ||
            (walk.FloorBlocks?.BlockSprite ?? default) != block ||
            stair.EnemyCount != native[29] || walk.FloorSwitches?.ActiveTriggers != native[30] ||
            stair.Solved != (native[31] != 0) || (stair.PuffFrame is not null) != (native[32] != 0) ||
            walk.Vitality.Health != native[33] || (walk.Respawn?.X >> 8) != native[34] || (walk.Respawn?.Y >> 8) != native[35])
            throw new InvalidDataException($"Native stair route differs at step {_sample}: Link {walk.Position} expected {position}, " +
                $"block {walk.FloorBlocks?.BlockSprite} expected {block}, respawn {walk.Respawn}, proof={Convert.ToHexString(native)}.");
        for (var index = 0; index < Tiles.Length; index++)
        {
            var tile = Tiles[index];
            var value = index < 2 ? gates.MetatileAt(tile)
                : tile == stair.Rule.Block ? stair.SourceTile(Initial[index]) : walk.FloorMetatile(tile, Initial[index]);
            if (value != native[11 + index] || walk.MetatileCollision(tile) != native[20 + index])
                throw new InvalidDataException($"Native stair route differs at step {_sample}, tile ${tile:x2}: " +
                    $"got {value:x2}/{walk.MetatileCollision(tile):x2} vs native {native[11+index]:x2}/{native[20+index]:x2}.");
        }
    }

    internal static WestStairReplay Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORWS\x01"u8))
            throw new InvalidDataException("Invalid west stair proof.");
        var frames = reader.ReadBytes(Duration * RecordSize);
        if (frames.Length != Duration * RecordSize || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid west stair proof size.");
        return new WestStairReplay(frames);
    }
}

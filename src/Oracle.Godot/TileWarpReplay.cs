using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Native walk, tile warp, and arrival suppression samples for the north Tree route.</summary>
internal sealed class TileWarpReplay(byte[] frames)
{
    internal const int Frames = 269;
    internal const int FirstDestination = 239;
    private const int RecordSize = 12;
    private int _sample;
    internal bool AtFirstDestination => _sample >= FirstDestination;
    internal bool Complete => _sample == Frames;
    internal DPad Input => Complete ? DPad.None : (DPad)frames[_sample * RecordSize];

    internal void VerifyTick(MakuWalk walk)
    {
        var row = frames.AsSpan(_sample++ * RecordSize, RecordSize);
        var position = NativeDungeonScrollTrace.ReadPosition(row[3..]);
        var camera = new RoomCamera(row[7], row[8]);
        var phase = (MakuWarpPhase)row[11];
        if (walk.RoomGroup != row[1] || walk.Room != row[2] || walk.Phase != phase || walk.Position != position ||
            walk.Camera != camera || walk.Facing != row[9] || (walk.SuppressedWarpTile ?? 255) != row[10])
            throw new InvalidDataException($"Native tile warp route differs at step {_sample}: room ${walk.RoomGroup:x2}{walk.Room:x2} vs ${row[1]:x2}{row[2]:x2}, " +
                $"Link {walk.Position} expected {position}, camera {walk.Camera} vs {camera}, facing {walk.Facing} vs {row[9]}, " +
                $"suppressed {(walk.SuppressedWarpTile ?? 255):x2} vs {row[10]:x2}, phase {walk.Phase} vs {phase}.");
    }

    internal static TileWarpReplay Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        var header = reader.ReadBytes(5);
        var frames = reader.ReadBytes(Frames * RecordSize);
        if (!header.AsSpan().SequenceEqual("ORPT\x01"u8) || frames.Length != Frames * RecordSize || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid tile warp round trip proof.");
        return new(frames);
    }
}

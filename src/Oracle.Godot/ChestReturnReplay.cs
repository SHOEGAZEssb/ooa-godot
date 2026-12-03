using Oracle.Core;
using System.Buffers.Binary;

namespace Oracle.Desktop;

/// <summary>Original walking samples and arrival snapshots for the connected chest return replay.</summary>
internal sealed class ChestReturnReplay(byte[] frames, byte[] scrollFrames)
{
    internal const int FirstLeg = 422;
    internal const int SecondLeg = 188;
    internal const int WalkFrames = FirstLeg + SecondLeg;
    private const int RecordSize = 16;
    private const int ScrollRecordSize = 9;
    private static readonly int FirstScroll = DungeonScroll.DurationFor(ScreenEdge.Down);
    private static readonly int AllScroll = FirstScroll + DungeonScroll.DurationFor(ScreenEdge.Left);
    private int _sample, _scrollSample;
    private bool Arrival => _sample == FirstLeg || _sample == FirstLeg + SecondLeg + 1;
    internal bool Complete => _sample == WalkFrames + 2 && _scrollSample == AllScroll;
    internal DPad Input => Arrival || Complete ? DPad.None : (DPad)frames[_sample * RecordSize];

    internal void VerifyTick(MakuWalk walk, MakuWarpPhase previousPhase)
    {
        if (previousPhase == MakuWarpPhase.Scrolling)
        {
            var scroll = scrollFrames.AsSpan(_scrollSample++ * ScrollRecordSize, ScrollRecordSize);
            var expectedPhase = scroll[7] == 2 ? MakuWarpPhase.Walking : MakuWarpPhase.Scrolling;
            var expectedLink = ReadPosition(scroll);
            if (walk.Position != expectedLink || unchecked((byte)walk.Camera.X) != scroll[4] ||
                unchecked((byte)walk.Camera.Y) != scroll[5] ||
                walk.Phase != expectedPhase)
                throw new InvalidDataException($"Native return scroll differs at update {_scrollSample}: " +
                    $"expected {expectedLink}, camera ({scroll[4]}, {scroll[5]}), got {walk.Position}, {walk.Camera}.");
            if (!Arrival || walk.Phase == MakuWarpPhase.Scrolling)
                return;
        }
        var arrival = Arrival;
        var native = frames.AsSpan(_sample++ * RecordSize, RecordSize);
        var position = ReadPosition(native[2..]);
        var gates = walk.EnemyShutters;
        if (native[1] != walk.Room || position != walk.Position || native[6] != walk.Camera.X || native[7] != walk.Camera.Y ||
            native[8] != walk.CountedGels + (walk.FlyingEnemies?.EnemyCount ?? 0) ||
            native[9] != (gates?.MetatileAt(7) ?? 0) || native[10] != (gates is not null ? gates.Collisions[7] : 0) ||
            native[11] != (gates?.MetatileAt(0x50) ?? 0) || native[12] != (gates is not null ? gates.Collisions[0x50] : 0) ||
            native[13] != walk.Vitality.Health || native[14] != walk.SmallKeys ||
            (arrival && native[15] != walk.DefeatedEnemySlots))
            throw new InvalidDataException($"Native return differs at sample {_sample}: {Convert.ToHexString(native)}, " +
                $"room ${walk.Room:x2}, Link {walk.Position}, camera {walk.Camera}, gates {gates?.MetatileAt(7):x2}/{gates?.MetatileAt(0x50):x2}.");
    }

    private static WalkingPosition ReadPosition(ReadOnlySpan<byte> native)
        => new(BinaryPrimitives.ReadUInt16LittleEndian(native[2..]), BinaryPrimitives.ReadUInt16LittleEndian(native));

    internal static ChestReturnReplay Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORCR\x02"u8))
            throw new InvalidDataException("Invalid chest return proof.");
        var scroll = reader.ReadBytes(AllScroll * ScrollRecordSize);
        var frames = reader.ReadBytes((WalkFrames + 2) * RecordSize);
        if (scroll.Length != AllScroll * ScrollRecordSize || frames.Length != (WalkFrames + 2) * RecordSize || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid chest return proof size.");
        return new ChestReturnReplay(frames, scroll);
    }
}

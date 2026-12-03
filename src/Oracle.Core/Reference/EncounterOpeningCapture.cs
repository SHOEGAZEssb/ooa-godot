using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Original cutscene artwork and proof rows, kept separate from actor simulation.</summary>
public sealed class EncounterOpeningCapture
{
    public int Frames { get; }
    public const int Size = 24;
    private const int PoseBytes = Size * Size * 4;
    private const int TileBytes = 16 * 16 * 3;
    private const int RowBytes = 50;
    private readonly byte[] _data;
    private int _step;
    public int PoseCount { get; }
    public bool Complete => _step == Frames;
    public DPad Direction => (DPad)_data[TileBytes + PoseCount * PoseBytes + _step * RowBytes];
    public ReadOnlySpan<byte> TilePatch => _data.AsSpan(0, TileBytes);
    public ReadOnlySpan<byte> Pose(int index) => _data.AsSpan(TileBytes + index * PoseBytes, PoseBytes);

    private EncounterOpeningCapture(byte[] data, int poseCount, int frames)
        => (_data, PoseCount, Frames) = (data, poseCount, frames);

    public static EncounterOpeningCapture Read(Stream source)
    {
        Span<byte> header = stackalloc byte[8];
        source.ReadExactly(header);
        var frames = BinaryPrimitives.ReadUInt16LittleEndian(header[6..]);
        if (!header[..5].SequenceEqual("ORRI\x03"u8) || (frames, header[5]) is not ((381, 11) or (437, 13)))
            throw new InvalidDataException("Invalid encounter opening capture.");
        var data = new byte[TileBytes + header[5] * PoseBytes + frames * RowBytes];
        source.ReadExactly(data);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected trailing encounter opening data.");
        return new EncounterOpeningCapture(data, header[5], frames);
    }

    public void VerifyTick(MakuWalk walk)
    {
        var row = _data.AsSpan(TileBytes + PoseCount * PoseBytes + _step++ * RowBytes, RowBytes);
        var opening = walk.Opening ?? throw new InvalidDataException("The original encounter opening did not start.");
        var position = Position(row[1..]);
        var text = BinaryPrimitives.ReadUInt16LittleEndian(row[12..]);
        if (walk.Position != position || walk.Facing != row[5] || opening.State != row[6] ||
            (walk.Restrictions != LinkRestrictions.None) != (row[7] != 0) || walk.TransitionsLocked != (row[8] != 0) ||
            walk.ActiveArchers != row[9] || walk.FloorMetatile(opening.Recipe.Tile, 0xdc) != row[10] ||
            walk.MetatileCollision(opening.Recipe.Tile) != row[11] || (walk.EncounterText ?? 0) != text)
            throw new InvalidDataException($"Native opening update {_step}: Link {walk.Position}/{position}, facing {walk.Facing}/{row[5]}, " +
                $"scene {opening.State}/{row[6]}, tile {walk.FloorMetatile(opening.Recipe.Tile, 0xdc):x2}/{row[10]:x2}, text {walk.EncounterText:x4}/{text:x4}.");
        VerifySprite(opening.Npc, row[14..], "NPC");
        VerifySprite(opening.RightActor, row[23..], "right actor");
        VerifySprite(opening.LeftActor, row[32..], "left actor");
        VerifySprite(opening.Effect, row[41..], "puff");
        if (Complete && (!opening.Handoff || walk.Archers.Count != 2 ||
                         walk.Archers[0].State != 8 || walk.Archers[1].State != 0 ||
                         walk.Archers[0].Position != opening.LeftActor.Position ||
                         walk.Archers[1].Position != opening.RightActor.Position))
            throw new InvalidDataException("The original enemy handoff did not preserve initialization order and position.");
    }

    private void VerifySprite(CutsceneSprite actual, ReadOnlySpan<byte> native, string name)
    {
        var z = BinaryPrimitives.ReadInt16LittleEndian(native[6..]);
        // Both down-facing animation phases have additional native
        // artwork variants in the delayed fixture.
        var pose = native[8] switch { 255 => (int?)null, 11 => 9, 12 => 10, _ => native[8] };
        if (actual.Present != (native[0] != 0) || (actual.Present && (actual.Position != Position(native[2..]) || actual.Z != z || actual.Pose != pose)))
            throw new InvalidDataException($"Native opening update {_step}, {name}: pose {actual.Pose}/{pose}, z {actual.Z}/{z}, " +
                $"position {actual.Position}/{Position(native[2..])}, present {actual.Present}/{native[0]}.");
    }

    private static WalkingPosition Position(ReadOnlySpan<byte> row)
        => new(BinaryPrimitives.ReadUInt16LittleEndian(row[2..]), BinaryPrimitives.ReadUInt16LittleEndian(row));
}

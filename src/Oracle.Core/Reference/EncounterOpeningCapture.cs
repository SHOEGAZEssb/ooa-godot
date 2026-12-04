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
    private ReadOnlySpan<byte> Record => _data.AsSpan(TileBytes + PoseCount * PoseBytes + _step * RowBytes, RowBytes);
    public DPad Direction => (DPad)Record[0];
    public WalkingPosition InitialPosition => Position(_data.AsSpan(TileBytes + PoseCount * PoseBytes + 1));
    public byte InitialFacing => _data[TileBytes + PoseCount * PoseBytes + 5];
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
        var opening = walk.Opening ?? throw new InvalidDataException("The original encounter opening did not start.");
        VerifyTick(opening, walk.Position, walk.Facing, walk.Restrictions, walk.TransitionsLocked, walk.Archers,
            walk.FloorMetatile(opening.Recipe.Tile, 0xdc), walk.MetatileCollision(opening.Recipe.Tile), walk.EncounterText);
    }

    public void VerifyTick(LogicalRoomWalk walk, byte initialTile)
    {
        var opening = walk.OpeningEncounter ?? throw new InvalidDataException("The room encounter opening did not start.");
        VerifyTick(opening, walk.Position, walk.Facing, walk.Restrictions, walk.EncounterTransitionsLocked, walk.EncounterArchers,
            walk.ChangedTiles.GetValueOrDefault((int)opening.Recipe.Tile, initialTile),
            walk.Collisions[opening.Recipe.Tile], walk.EncounterText);
    }

    private void VerifyTick(EncounterOpening opening, WalkingPosition actual, int facing, LinkRestrictions restrictions,
        bool transitionsLocked, IReadOnlyList<CardinalArcher> archers, byte tile, byte collision, ushort? actualText)
    {
        var row = Record;
        _step++;
        var position = Position(row[1..]);
        var text = BinaryPrimitives.ReadUInt16LittleEndian(row[12..]);
        if (actual != position || facing != row[5] || opening.State != row[6] ||
            (restrictions != LinkRestrictions.None) != (row[7] != 0) || transitionsLocked != (row[8] != 0) ||
            archers.Count(actor => actor.Defeat.CountsAsEnemy) != row[9] || tile != row[10] ||
            collision != row[11] || (actualText ?? 0) != text)
            throw new InvalidDataException($"Native opening update {_step}: Link {actual}/{position}, facing {facing}/{row[5]}, " +
                $"scene {opening.State}/{row[6]}, tile {tile:x2}/{row[10]:x2}, text {actualText:x4}/{text:x4}, " +
                $"collision {collision:x2}/{row[11]:x2}, lock {restrictions}/{row[7]}, actors {archers.Count}/{row[9]}.");
        VerifySprite(opening.Npc, row[14..], "NPC");
        VerifySprite(opening.RightActor, row[23..], "right actor");
        VerifySprite(opening.LeftActor, row[32..], "left actor");
        VerifySprite(opening.Effect, row[41..], "puff");
        if (Complete && (!opening.Handoff || archers.Count != 2 ||
                         archers[0].State != 8 || archers[1].State != 0 ||
                         archers[0].Position != opening.LeftActor.Position ||
                         archers[1].Position != opening.RightActor.Position))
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

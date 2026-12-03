using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Original chest artwork and live updates through the native item award.</summary>
public sealed class ScriptedChestCapture
{
    public const int Frames = 33;
    public const int SpriteSize = 24;
    private const int PatchBytes = 16 * 16 * 3;
    private const int SpriteBytes = SpriteSize * SpriteSize * 4;
    private const int RowBytes = 7;

    private readonly byte[] _data;
    private int _step;
    private ScriptedChestCapture(byte[] data) => _data = data;

    public bool Complete => _step == Frames;
    public ReadOnlySpan<byte> OpenTile => _data.AsSpan(5, PatchBytes);
    public ReadOnlySpan<byte> Sprite => _data.AsSpan(5 + PatchBytes, SpriteBytes);

    public static ScriptedChestCapture Read(Stream source)
    {
        var data = new byte[5 + PatchBytes + SpriteBytes + Frames * RowBytes];
        source.ReadExactly(data);
        if (!data.AsSpan(0, 5).SequenceEqual("ORSF\x01"u8) || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid scripted treasure capture.");
        return new ScriptedChestCapture(data);
    }

    public void VerifyTick(ScriptedChestAcquisition chest)
    {
        var row = _data.AsSpan(5 + PatchBytes + SpriteBytes + _step++ * RowBytes, RowBytes);
        var position = new WalkingPosition(BinaryPrimitives.ReadUInt16LittleEndian(row[2..]),
            BinaryPrimitives.ReadUInt16LittleEndian(row));
        if (chest.TreasurePosition != position || (chest.GrantedTreasure == 5) != (row[4] != 0) ||
            (chest.Text is not null) != (row[5] != 0) || chest.BlocksControl != (row[6] != 0) || !chest.Visible || !chest.Open)
            throw new InvalidDataException($"Native scripted chest update {_step}: {chest.TreasurePosition}/{position}, grant {chest.GrantedTreasure:x2}.");
    }
}

namespace Oracle.Core;

/// <summary>Native fixed-position treasure presentation art and a transition regression.</summary>
public sealed class TreasureReturnCapture
{
    public const int Size = 64;
    public const int PresentationFrames = 91;
    private const int PoseBytes = Size * Size * 4;
    private const int StateBytes = 5;
    private readonly byte[] _poses, _frames, _states, _outgoing, _incoming;
    private TreasureReturnCapture(byte[] poses, byte[] frames, byte[] states, byte[] outgoing, byte[] incoming)
        => (_poses, _frames, _states, _outgoing, _incoming) = (poses, frames, states, outgoing, incoming);

    public int PoseCount => _poses.Length / PoseBytes;
    public ReadOnlySpan<byte> Pose(int index) => _poses.AsSpan(index * PoseBytes, PoseBytes);
    public int PoseAt(int age) => _frames[Math.Clamp(age, 0, _frames.Length - 1)];

    public static TreasureReturnCapture Read(Stream source)
    {
        using var reader = new BinaryReader(source);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORSR\x01"u8))
            throw new InvalidDataException("Invalid treasure return capture.");
        var count = reader.ReadByte();
        var frames = reader.ReadBytes(PresentationFrames);
        var poses = reader.ReadBytes(count * PoseBytes);
        var states = reader.ReadBytes(PresentationFrames * StateBytes);
        var outgoing = reader.ReadBytes(DirectRoomFade.OutUpdates);
        var incoming = reader.ReadBytes(DirectRoomFade.InUpdates);
        if (count is 0 or > 32 || frames.Length != PresentationFrames || frames.Any(index => index >= count) ||
            poses.Length != count * PoseBytes || states.Length != PresentationFrames * StateBytes ||
            outgoing.Length != DirectRoomFade.OutUpdates || incoming.Length != DirectRoomFade.InUpdates || source.ReadByte() != -1)
            throw new InvalidDataException("Incomplete treasure return capture.");
        return new(poses, frames, states, outgoing, incoming);
    }

    public void VerifyPresentation(ScriptedChestAcquisition chest)
    {
        if (chest.PresentationAge is not int age || age is < 0 or >= PresentationFrames)
            throw new InvalidDataException("The scripted treasure presentation started outside the original window.");
        var index = age * StateBytes;
        if ((chest.RoomFlags & 0x20) != _states[index] * 0x20 || chest.WarpRequested != (_states[index + 1] != 0) ||
            chest.Visible || !chest.BlocksControl)
            throw new InvalidDataException($"Native treasure return update {age}: flag or warp differs.");
    }

    public void VerifyFade(DirectRoomFade fade, int frame)
    {
        var offset = frame <= _outgoing.Length ? _outgoing[frame - 1] : _incoming[frame - _outgoing.Length - 1];
        if (fade.WhiteAmount != offset)
            throw new InvalidDataException($"Native room fade update {frame}: {fade.WhiteAmount}/{offset}.");
    }
}

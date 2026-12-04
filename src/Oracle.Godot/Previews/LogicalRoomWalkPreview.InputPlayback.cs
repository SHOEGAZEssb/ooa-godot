using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private byte[] _recordedRoomInput = [];

    internal void LoadInputReplay(Stream input)
    {
        if (input.Length is < 1 or > 36000)
            throw new InvalidDataException("A room input replay needs 1 to 36000 updates.");
        var frames = new byte[(int)input.Length];
        input.ReadExactly(frames);
        if (frames.Any(frame => (frame & 0x0c) != 0))
            throw new InvalidDataException("Room input bytes support only the D-pad and A/B.");
        _recordedRoomInput = frames;
    }

    private void ApplyRecordedInput(ref DPad buttons, ref ItemButtons items)
    {
        if ((uint)_walk.Frame >= _recordedRoomInput.Length)
            return;
        var frame = _recordedRoomInput[_walk.Frame];
        buttons = (DPad)(frame & 0xf0);
        items = (ItemButtons)(frame & 3);
    }

    private void ObserveReplayCompletion()
    {
        if (_recordedRoomInput.Length > 0 && _walk.Frame == _recordedRoomInput.Length)
            GD.Print($"LOGICAL_ROOM_INPUT_REPLAY_DONE {_game} {_walk.Room.Address} frame={_walk.Frame}");
    }
}

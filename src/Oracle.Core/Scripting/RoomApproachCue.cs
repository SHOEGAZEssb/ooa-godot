namespace Oracle.Core;

/// <summary>A sourced room script that intercepts an approach to an overworld edge.</summary>
public readonly record struct RoomApproachCue(LayoutAddress Room, ScreenEdge Edge, byte BoundaryDistance,
    byte DoneFlag, ushort Text, byte HoldUpdates, byte WalkUpdates)
{
    internal SceneProgram Program() => new(
        new(SceneOp.EndIfRoomFlags, Value: DoneFlag),
        new(SceneOp.ShowText, Value: Text),
        new(SceneOp.WaitFrames, Value: HoldUpdates),
        new(SceneOp.ApplyEffect, Value: DoneFlag, Effect: SceneEffect.SetRoomFlag),
        new(SceneOp.ApplyEffect, Value: WalkUpdates, Effect: SceneEffect.PublishCue),
        new(SceneOp.End));

    internal DPad Direction => Edge switch
    {
        ScreenEdge.Up => DPad.Up,
        ScreenEdge.Right => DPad.Right,
        ScreenEdge.Down => DPad.Down,
        ScreenEdge.Left => DPad.Left,
        _ => DPad.None,
    };

    internal bool IsApproached(WalkingPosition position, DPad input)
    {
        if ((input & Direction) == 0)
            return false;
        var distance = Edge switch
        {
            ScreenEdge.Up => position.Y >> 8,
            ScreenEdge.Right => 159 - (position.X >> 8),
            ScreenEdge.Down => 127 - (position.Y >> 8),
            ScreenEdge.Left => position.X >> 8,
            _ => int.MaxValue,
        };
        return distance >= 0 && distance < BoundaryDistance;
    }

    public static RoomApproachCue[] Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORAC\x01"u8) || reader.ReadByte() != (byte)game)
            throw new InvalidDataException("Invalid room approach cues.");
        var result = new RoomApproachCue[reader.ReadByte()];
        for (var index = 0; index < result.Length; index++)
        {
            var room = new LayoutAddress(reader.ReadByte(), reader.ReadByte());
            var edge = (ScreenEdge)reader.ReadByte();
            var distance = reader.ReadByte();
            var flag = reader.ReadByte();
            var text = reader.ReadUInt16();
            var wait = reader.ReadByte();
            var movement = reader.ReadByte();
            if (room.Group > 3 || edge > ScreenEdge.Left || distance is 0 or > 16 || flag == 0 ||
                text == 0 || wait == 0 || movement == 0)
                throw new InvalidDataException("Invalid scripted edge approach.");
            result[index] = new(room, edge, distance, flag, text, wait, movement);
        }
        if (reader.BaseStream.ReadByte() != -1)
            throw new InvalidDataException("Unexpected room approach cue payload.");
        return result;
    }
}

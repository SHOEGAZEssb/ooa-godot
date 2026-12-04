namespace Oracle.Core;

/// <summary>A scripted actor and pushable prop, with source-derived commands and motion operands.</summary>
public sealed record RoomPushEpisode(LayoutAddress Room, SceneBounds Approach, PushBodyRecipe Body, byte LeftFlag,
    byte RightFlag, SceneProgram Program, IReadOnlyList<PushSceneMotion> Motions, byte[] Sprite,
    byte SlideSound = 0, byte SettleControl = 0, byte SettleSound = 0)
{
    public const int SpriteSize = 24;

    public static RoomPushEpisode Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(4).AsSpan().SequenceEqual("ORPO"u8))
            throw new InvalidDataException("Invalid room push episode.");
        var version = reader.ReadByte();
        if (version is not (2 or 3) || reader.ReadByte() != (byte)game)
            throw new InvalidDataException("Invalid room push episode.");
        var room = new LayoutAddress(reader.ReadByte(), reader.ReadByte());
        var bounds = new SceneBounds(0, 0, reader.ReadByte(), reader.ReadByte());
        var body = new PushBodyRecipe(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte(),
            (DPad)reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadUInt16(),
            reader.ReadByte(), reader.ReadByte(), reader.ReadByte());
        var left = reader.ReadByte();
        var right = reader.ReadByte();
        if (room.Group > 3 || !bounds.IsValid || body.X >= 160 || body.Y >= 128 ||
            body.RadiusX == 0 || body.RadiusY == 0 || body.PressureUpdates == 0 || body.SlideUpdates == 0 ||
            body.SlideSpeed == 0 || body.SlideSpeed * body.SlideUpdates != 0x1000 ||
            body.Directions is not (DPad.Left | DPad.Right) || left == 0 || right == 0 || (left & right) != 0)
            throw new InvalidDataException("Invalid push actor geometry or timing.");
        byte slideSound = 0, settleControl = 0, settleSound = 0;
        if (version == 3)
        {
            slideSound = reader.ReadByte();
            settleControl = reader.ReadByte();
            settleSound = reader.ReadByte();
            if (slideSound is < NativeSoundClip.FirstEffect or >= 0xf0 || settleControl != RoomAudio.StopEffectsCommand ||
                settleSound is < NativeSoundClip.FirstEffect or >= 0xf0)
                throw new InvalidDataException("Invalid push actor sound commands.");
        }
        var script = SceneProgram.Read(reader);
        var motions = new PushSceneMotion[reader.ReadByte()];
        for (var i = 0; i < motions.Length; i++)
        {
            var motion = new PushSceneMotion((PushSceneMotionKind)reader.ReadByte(), reader.ReadByte(), reader.ReadByte(),
                reader.ReadInt16());
            if (!Enum.IsDefined(motion.Kind))
                throw new InvalidDataException("Invalid scripted actor motion.");
            motions[i] = motion;
        }
        var pixels = new byte[SpriteSize * SpriteSize * 4];
        source.ReadExactly(pixels);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected push episode payload.");
        return new(room, bounds, body, left, right, script, motions, pixels, slideSound, settleControl, settleSound);
    }
}

public enum PushSceneMotionKind : byte { Hop, Approach, PlayerWaypoint, WalkActor, Slide, WalkActorVertical }
public readonly record struct PushSceneMotion(PushSceneMotionKind Kind, byte X, byte Y, short Speed);

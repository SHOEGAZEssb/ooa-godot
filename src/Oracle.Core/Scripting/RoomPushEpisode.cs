namespace Oracle.Core;

/// <summary>A scripted actor and pushable prop, with source-derived commands and motion operands.</summary>
public sealed record RoomPushEpisode(LayoutAddress Room, SceneBounds Approach, PushBodyRecipe Body, byte LeftFlag,
    byte RightFlag, SceneProgram Program, IReadOnlyList<PushSceneMotion> Motions, byte[] Sprite,
    byte SlideSound = 0, byte SettleControl = 0, byte SettleSound = 0, PushExitGuard? ExitGuard = null, PushActorTalk? IdleTalk = null, PushPlayerAnimation? PlayerAnimation = null)
{
    public const int SpriteSize = 24;

    public IEnumerable<ushort> TextIds
    {
        get
        {
            foreach (var id in Program.TextIds)
                yield return id;
            if (ExitGuard is { } guard)
                yield return guard.Text;
            if (IdleTalk is { } talk)
                yield return talk.Text;
        }
    }

    public static RoomPushEpisode Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(4).AsSpan().SequenceEqual("ORPO"u8))
            throw new InvalidDataException("Invalid room push episode.");
        var version = reader.ReadByte();
        if (version is not (2 or 3 or 4 or 5 or 6 or 7 or 8 or 9 or 10) || reader.ReadByte() != (byte)game)
            throw new InvalidDataException("Invalid room push episode.");
        var room = new LayoutAddress(reader.ReadByte(), reader.ReadByte());
        var bounds = new SceneBounds(0, 0, reader.ReadByte(), reader.ReadByte());
        var body = new PushBodyRecipe(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte(),
            (DPad)reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadUInt16(),
            reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), version >= 7 ? reader.ReadUInt16() : (ushort)0);
        var left = reader.ReadByte();
        var right = reader.ReadByte();
        if (room.Group > 3 || !bounds.IsValid || body.X >= 160 || body.Y >= 128 ||
            body.RadiusX == 0 || body.RadiusY == 0 || body.PressureUpdates == 0 || body.SlideUpdates == 0 ||
            body.SlideSpeed == 0 || body.SlideSpeed * body.SlideUpdates != 0x1000 ||
            (version >= 7 && body.NativePusherStep is 0 or > 0x100) ||
            body.Directions is not (DPad.Left | DPad.Right) || left == 0 || right == 0 || (left & right) != 0)
            throw new InvalidDataException("Invalid push actor geometry or timing.");
        byte slideSound = 0, settleControl = 0, settleSound = 0;
        if (version >= 3)
        {
            slideSound = reader.ReadByte();
            settleControl = reader.ReadByte();
            settleSound = reader.ReadByte();
            if (slideSound is < NativeSoundClip.FirstEffect or >= 0xf0 || settleControl != RoomAudio.StopEffectsCommand ||
                settleSound is < NativeSoundClip.FirstEffect or >= 0xf0)
                throw new InvalidDataException("Invalid push actor sound commands.");
        }
        PushExitGuard? guard = null;
        if (version >= 4)
        {
            guard = new(reader.ReadByte(), reader.ReadByte(), reader.ReadUInt16());
            if (guard.Value is { East: 0 or >= 160 } or { South: 0 or >= 128 } or { Text: 0 })
                throw new InvalidDataException("Invalid push episode exit warning.");
        }
        PushActorTalk? idleTalk = null;
        if (version >= 8)
        {
            var talk = new PushActorTalk(reader.ReadByte(), reader.ReadByte(), reader.ReadUInt16());
            if (talk != default)
            {
                if (talk is { RadiusY: 0 } or { RadiusX: 0 } or { Text: 0 })
                    throw new InvalidDataException("Invalid idle push actor dialogue.");
                idleTalk = talk;
            }
        }
        PushPlayerAnimation? playerAnimation = null;
        if (version >= 9)
        {
            var animation = new PushPlayerAnimation(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadUInt16(), reader.ReadUInt16());
            if (animation != default)
            {
                if (animation is { LeadUpdates: 0 } or { LoopFrameUpdates: 0 } or { RestFacing: > 3 } ||
                    animation.RestAfterRight <= body.SlideUpdates || animation.RestAfterLeft <= body.SlideUpdates)
                    throw new InvalidDataException("Invalid push scene player animation.");
                playerAnimation = animation;
            }
        }
        var script = SceneProgram.Read(reader);
        var motions = new PushSceneMotion[reader.ReadByte()];
        for (var i = 0; i < motions.Length; i++)
        {
            var motion = new PushSceneMotion((PushSceneMotionKind)reader.ReadByte(), reader.ReadByte(), reader.ReadByte(),
                reader.ReadInt16(), version >= 5 ? reader.ReadByte() : (byte)0);
            if (!Enum.IsDefined(motion.Kind) ||
                (version < 6 && motion.Kind >= PushSceneMotionKind.AnimateActor) ||
                (motion.Kind == PushSceneMotionKind.AnimateActor && (motion.X == 0 || motion.Y != 0 || motion.Speed != 0)) ||
                (motion.Kind is PushSceneMotionKind.WalkActor or PushSceneMotionKind.WalkActorVertical or PushSceneMotionKind.Slide &&
                    (version < 10 && motion.Y != 0 || motion.Y is > 4 and < 255)) ||
                (motion.Kind == PushSceneMotionKind.NativeApproach
                    ? motion.Speed is <= 0 or > byte.MaxValue || !ActorMotion.SupportsNativeSpeed((byte)motion.Speed) ||
                      motion.ArrivalRadius == 0 || motion.X >= 160 || motion.Y >= 128
                    : motion.ArrivalRadius != 0))
                throw new InvalidDataException("Invalid scripted actor motion.");
            motions[i] = motion;
        }
        var pixels = new byte[SpriteSize * SpriteSize * 4];
        source.ReadExactly(pixels);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected push episode payload.");
        return new(room, bounds, body, left, right, script, motions, pixels, slideSound, settleControl, settleSound, guard, idleTalk, playerAnimation);
    }
}

/// <summary>Original exit limits while a scripted actor waits for a push.</summary>
public readonly record struct PushExitGuard(byte East, byte South, ushort Text)
{
    internal WalkingPosition? Constrain(WalkingPosition position, DPad buttons)
    {
        if ((buttons & DPad.Down) != 0 && (position.Y >> 8) >= South)
            return position with { Y = (ushort)((South << 8) | (position.Y & 0xff)) };
        if ((buttons & DPad.Right) != 0 && (position.X >> 8) >= East)
            return position with { X = (ushort)((East << 8) | (position.X & 0xff)) };
        return null;
    }
}

/// <summary>Ordinary talk enabled for the scripted actor while awaiting a push.</summary>
public readonly record struct PushActorTalk(byte RadiusY, byte RadiusX, ushort Text);

/// <summary>Original player pose timings for the scripted part of a push.</summary>
public readonly record struct PushPlayerAnimation(byte LeadUpdates, byte LoopFrameUpdates, byte RestFacing,
    ushort RestAfterRight, ushort RestAfterLeft)
{
    internal PushPlayerPose At(ScreenEdge direction, int age, int slideUpdates)
    {
        if (age >= (direction == ScreenEdge.Left ? RestAfterLeft : RestAfterRight))
            return new(RestFacing, 0, false);
        // The last moving pose stays visible until the scene cues the rest pose.
        var movingAge = Math.Min(age, slideUpdates);
        var frame = movingAge <= LeadUpdates ? 0 : 1 - ((movingAge - LeadUpdates - 1) / LoopFrameUpdates % 2);
        return new((int)direction, frame, true);
    }
}

public readonly record struct PushPlayerPose(int Facing, int Frame, bool Pushing);

public enum PushSceneMotionKind : byte { Hop, Approach, PlayerWaypoint, WalkActor, Slide, WalkActorVertical, NativeApproach, AnimateActor, HopHoldingPose }
public readonly record struct PushSceneMotion(PushSceneMotionKind Kind, byte X, byte Y, short Speed, byte ArrivalRadius = 0)
{
    // Axis motions can face along their path, hold the scripted pose, or specify an explicit direction.
    internal int ActorFacing(int current, int movement) => Y switch { 0 => movement, 255 => current, _ => Y - 1 };
}

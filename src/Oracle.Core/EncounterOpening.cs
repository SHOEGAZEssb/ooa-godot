namespace Oracle.Core;

/// <summary>Source-backed opening beats before the first line of an encounter.</summary>
public sealed record EncounterOpeningRecipe(WalkingPosition Npc, WalkingPosition Puff,
    byte PuffDelay, byte PatchDelay, byte Tile, byte Replacement, byte Collision,
    short JumpVelocity, byte Gravity, ushort FirstLine, ushort SecondLine,
    WalkingPosition Approach, byte ApproachRadiusY, byte ApproachRadiusX, ushort Challenge,
    byte ChallengeDelay, byte ConvertDelay, byte HopPause);

public readonly record struct CutsceneSprite(WalkingPosition Position, short Z, int? Pose, bool Present = true);

/// <summary>Native fixed-point vertical motion, shared by scripted jumps.</summary>
internal sealed class ScriptedHop(short initialSpeed, byte gravity)
{
    private int _speed = initialSpeed;
    public short Z { get; private set; }
    public bool Landed { get; private set; }

    public void Tick()
    {
        if (Landed)
            return;
        Z = checked((short)Math.Min(0, Z + _speed));
        Landed = Z == 0;
        _speed += gravity;
    }
}

/// <summary>Composes the tile reveal, actor cues, challenge, and combat handoff.</summary>
public sealed class EncounterOpening(EncounterOpeningRecipe recipe, WalkingPosition right, WalkingPosition left)
{
    private int _age;
    private int _rightPoseAge;
    private int _leftPoseAge;
    private int _rightLandedAt = -1;
    private int _leftLandedAt = -1;
    private int _leftSignalAt;
    private int _releaseAt;
    private int _rightNextHop;
    private int _leftNextHop;
    private bool _rightReady;
    private bool _leftReady;
    private byte _rightFacing = 3;
    private byte _leftFacing = 1;
    private int _reactionAt;
    private int _convertAt;
    private int _challengeAt;
    private ScriptedHop? _rightHop;
    private ScriptedHop? _leftHop;
    public EncounterOpeningRecipe Recipe { get; } = recipe;
    public int State { get; private set; }
    internal int ObserverPoseAge => _age - 1;
    public ushort? Text { get; private set; }
    public bool ReadyToApproach => State == 5;
    public bool LocksMovement => State != 5 && !Handoff;
    public bool Handoff => _convertAt != 0 && _age >= _convertAt + 2;
    public int Converted => _convertAt == 0 ? 0 : Math.Clamp(_age - _convertAt, 0, 2);
    public bool PatchPublished => State != 0;

    private int PatchFrame => 2 + Recipe.PuffDelay + Recipe.PatchDelay;
    private static int ActorPose(byte facing, int age) => facing switch
    {
        2 => (age / 16 & 1) == 0 ? 9 : 10,
        3 => (age / 16 & 1) == 0 ? 2 : 5,
        _ => (age / 16 & 1) == 0 ? 1 : 4,
    };

    public CutsceneSprite Npc => new(Recipe.Npc, 0, ((_age - 1) / 12 & 1) == 0 ? 0 : 3);
    public CutsceneSprite RightActor => new(right, _rightHop?.Z ?? 0, _age > 1 ? ActorPose(_rightFacing, _rightPoseAge) : null);
    public CutsceneSprite LeftActor => new(left, _leftHop?.Z ?? 0, Converted < 2 ? ActorPose(_leftFacing, _leftPoseAge) : null, Converted < 2);
    public CutsceneSprite Effect
    {
        get
        {
            var frame = RoomRevealPuff.FrameAt(_age - 1 - Recipe.PuffDelay);
            return new(Recipe.Puff, 0, frame switch { null => null, < 6 => 6, < 14 => 7, _ => 8 }, frame.HasValue);
        }
    }

    internal void Tick(WalkingPosition link, ReadOnlySpan<byte> contactAngles)
    {
        if (Text is not null || Handoff)
            return;

        _age++;
        if (State >= 5)
        {
            TickApproach(link, contactAngles);
            return;
        }
        if (_age == PatchFrame)
            State = 1;
        if (_leftSignalAt != 0 && _age == _leftSignalAt)
            State = 3;

        TickActor(ref _rightHop, ref _rightLandedAt, ref _rightPoseAge, PatchFrame, startDelay: 4, minimumAge: 2);
        TickActor(ref _leftHop, ref _leftLandedAt, ref _leftPoseAge, _leftSignalAt, startDelay: 3, minimumAge: 1);

        if (_age == _rightLandedAt + 2 && _rightLandedAt >= 0)
            State = 2;
        if (_age == _leftLandedAt + 2 && _leftLandedAt >= 0)
            State = 4;
        if (_age == _rightLandedAt + 33 && _rightLandedAt >= 0)
            Text = Recipe.FirstLine;
        if (_age == _leftLandedAt + 34 && _leftLandedAt >= 0)
            Text = Recipe.SecondLine;
        if (_age == _releaseAt)
        {
            State = 5;
            (_rightNextHop, _leftNextHop) = (_age + 4, _age + Recipe.HopPause + 3);
            _rightLandedAt = _leftLandedAt = -1;
        }
    }

    private void TickActor(ref ScriptedHop? hop, ref int landedAt, ref int poseAge,
        int signalAt, int startDelay, int minimumAge)
    {
        if (signalAt != 0 && _age == signalAt + startDelay)
            hop = new ScriptedHop(Recipe.JumpVelocity, Recipe.Gravity);
        if (hop is { Landed: false })
            hop.Tick();
        if (hop?.Landed == true && landedAt < 0)
            landedAt = _age;

        // The script holds the current animation from jump setup until
        // the actor has processed the landing signal.
        if (_age >= minimumAge &&
            (signalAt == 0 || _age < signalAt + startDelay - 1 || (landedAt >= 0 && _age > landedAt + 1)))
            poseAge++;
    }

    private void TickApproach(WalkingPosition link, ReadOnlySpan<byte> contactAngles)
    {
        if (State == 5 && ContactGeometry.Overlaps(Recipe.Approach, link,
                Recipe.ApproachRadiusY + 6, Recipe.ApproachRadiusX + 6))
            State = 6;

        TickChallengeActor(ref _rightHop, ref _rightLandedAt, ref _rightPoseAge, ref _rightNextHop,
            ref _rightReady, ref _rightFacing, right, link, contactAngles);
        if (Converted < 2)
            TickChallengeActor(ref _leftHop, ref _leftLandedAt, ref _leftPoseAge, ref _leftNextHop,
                ref _leftReady, ref _leftFacing, left, link, contactAngles);

        if (State == 6 && _rightReady && _leftReady && _reactionAt == 0)
            _reactionAt = _age + 1;
        if (_age == _reactionAt)
            State = 7;
        if (_reactionAt != 0 && _age == _reactionAt + 1)
        {
            State = 8;
            _challengeAt = _age + Recipe.ChallengeDelay + 1;
        }
        if (_age == _challengeAt)
            Text = Recipe.Challenge;
        if (_age == _convertAt)
            State = 9;
    }

    private void TickChallengeActor(ref ScriptedHop? hop, ref int landedAt, ref int poseAge,
        ref int nextHop, ref bool ready, ref byte facing, WalkingPosition actor, WalkingPosition link,
        ReadOnlySpan<byte> contactAngles)
    {
        if (ready)
        {
            poseAge++;
            return;
        }

        if (_age == nextHop)
        {
            hop = new ScriptedHop(Recipe.JumpVelocity, Recipe.Gravity);
            landedAt = -1;
        }
        if (hop is { Landed: false })
        {
            hop.Tick();
            if (hop.Landed)
                landedAt = _age;
        }
        if (landedAt >= 0 && _age == landedAt + 2)
        {
            if (State == 6)
            {
                facing = (byte)(((ContactGeometry.AngleToward(actor, link, contactAngles) + 4) & 31) >> 3);
                (poseAge, ready) = (1, true);
                return;
            }

            // The original actor waits after the landing, then re-enters its hop script.
            nextHop = _age + Recipe.HopPause + 2;
        }
        if (_age < nextHop - 1 || (landedAt >= 0 && _age > landedAt + 1))
            poseAge++;
    }

    internal void CloseText()
    {
        if (Text is null)
            return;
        if (Text == Recipe.FirstLine)
            _leftSignalAt = _age + 31;
        else if (Text == Recipe.SecondLine)
            _releaseAt = _age + 32;
        else
            _convertAt = _age + Recipe.ConvertDelay + 2;
        Text = null;
    }
}

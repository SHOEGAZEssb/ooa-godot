namespace Oracle.Core;

/// <summary>Source-backed actor setup and opening event program.</summary>
public sealed record EncounterOpeningRecipe(WalkingPosition Npc, WalkingPosition Puff,
    byte PuffDelay, byte Tile, byte Replacement, byte Collision, short JumpVelocity, byte Gravity,
    WalkingPosition Approach, byte ApproachRadiusY, byte ApproachRadiusX, byte HopPause, SceneProgram Program)
{
    public ushort FirstLine => Program.TextIds.First();
    public ushort SecondLine => Program.TextIds.ElementAt(1);
    public ushort Challenge => Program.TextIds.Last();
}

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
    private int _rightSignalAt;
    private int _rightNextHop;
    private int _leftNextHop;
    private bool _rightReady;
    private bool _leftReady;
    private byte _rightFacing = 3;
    private byte _leftFacing = 1;
    private int _convertAt;
    private ScriptedHop? _rightHop;
    private ScriptedHop? _leftHop;
    public EncounterOpeningRecipe Recipe { get; } = recipe;
    public int State { get; private set; }
    internal int ObserverPoseAge => _age - 1;
    private SceneScript? _script;
    public ushort? Text => _script?.Text;
    public bool ReadyToApproach => State == 5;
    public bool LocksMovement => State != 5 && !Handoff;
    public bool Handoff => _script?.Complete == true;
    public int Converted => _convertAt == 0 ? 0 : Math.Clamp(_age - _convertAt, 0, 2);
    public bool PatchPublished => State != 0;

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
        var wasApproaching = State >= 5;
        var signals = SceneSignal.None;
        if (_rightLandedAt >= 0)
            signals |= SceneSignal.FirstActorLanded;
        if (_leftLandedAt >= 0)
            signals |= SceneSignal.SecondActorLanded;
        if (ReadyToApproach && ContactGeometry.Overlaps(Recipe.Approach, link,
                Recipe.ApproachRadiusY + 6, Recipe.ApproachRadiusX + 6))
            signals |= SceneSignal.PlayerApproached;
        if (_rightReady && _leftReady)
            signals |= SceneSignal.BothActorsReady;

        _script ??= new SceneScript(Recipe.Program, ApplyCue);
        _script.Tick(signals, link);
        if (wasApproaching)
        {
            TickChallengeActor(ref _rightHop, ref _rightLandedAt, ref _rightPoseAge, ref _rightNextHop,
                ref _rightReady, ref _rightFacing, right, link, contactAngles);
            if (Converted < 2)
                TickChallengeActor(ref _leftHop, ref _leftLandedAt, ref _leftPoseAge, ref _leftNextHop,
                    ref _leftReady, ref _leftFacing, left, link, contactAngles);
            return;
        }

        TickActor(ref _rightHop, ref _rightLandedAt, ref _rightPoseAge, _rightSignalAt, startDelay: 4, minimumAge: 2);
        TickActor(ref _leftHop, ref _leftLandedAt, ref _leftPoseAge, _leftSignalAt, startDelay: 3, minimumAge: 1);
        if (ReadyToApproach)
        {
            (_rightNextHop, _leftNextHop) = (_age + 4, _age + Recipe.HopPause + 3);
            _rightLandedAt = _leftLandedAt = -1;
        }
    }

    private void ApplyCue(SceneEffect effect, byte cue)
    {
        if (effect != SceneEffect.PublishCue || cue > 9 || cue != State + 1)
            throw new InvalidDataException("Invalid actor cue for this opening program.");
        State = cue;
        if (cue == 1)
            _rightSignalAt = _age;
        else if (cue == 3)
            _leftSignalAt = _age;
        else if (cue == 9)
            _convertAt = _age;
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

    internal void CloseText() => _script?.CloseText();
}

namespace Oracle.Core;

/// <summary>Source-backed opening beats before the first line of an encounter.</summary>
public sealed record EncounterOpeningRecipe(WalkingPosition Npc, WalkingPosition Puff,
    byte PuffDelay, byte PatchDelay, byte Tile, byte Replacement, byte Collision,
    short JumpVelocity, byte Gravity, ushort FirstLine, ushort SecondLine);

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

/// <summary>Composes scripted actors, a tile reveal, and the encounter's first dialogue.</summary>
public sealed class EncounterOpening(EncounterOpeningRecipe recipe, WalkingPosition right, WalkingPosition left)
{
    private int _age;
    private int _rightPoseAge;
    private int _leftPoseAge;
    private int _rightLandedAt = -1;
    private int _leftLandedAt = -1;
    private int _leftSignalAt;
    private int _releaseAt;
    private ScriptedHop? _rightHop;
    private ScriptedHop? _leftHop;
    public EncounterOpeningRecipe Recipe { get; } = recipe;
    public int State { get; private set; }
    public ushort? Text { get; private set; }
    public bool ReadyToApproach => State == 5;
    public bool PatchPublished => State != 0;

    private int PatchFrame => 2 + Recipe.PuffDelay + Recipe.PatchDelay;
    private int RightAnimation => (_rightPoseAge / 16 & 1) == 0 ? 2 : 5;
    public CutsceneSprite Npc => new(Recipe.Npc, 0, ((_age - 1) / 12 & 1) == 0 ? 0 : 3);
    public CutsceneSprite RightActor => new(right, _rightHop?.Z ?? 0, _age > 1 ? RightAnimation : null);
    public CutsceneSprite LeftActor => new(left, _leftHop?.Z ?? 0, (_leftPoseAge / 16 & 1) == 0 ? 1 : 4);
    public CutsceneSprite Effect
    {
        get
        {
            var frame = RoomRevealPuff.FrameAt(_age - 1 - Recipe.PuffDelay);
            return new(Recipe.Puff, 0, frame switch { null => null, < 6 => 6, < 14 => 7, _ => 8 }, frame.HasValue);
        }
    }

    internal void Tick()
    {
        if (Text is not null || ReadyToApproach)
            return;

        _age++;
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
            State = 5;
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

    internal void CloseText()
    {
        if (Text is null)
            return;
        if (Text == Recipe.FirstLine)
            _leftSignalAt = _age + 31;
        else
            _releaseAt = _age + 32;
        Text = null;
    }
}

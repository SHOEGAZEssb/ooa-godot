namespace Oracle.Core;

/// <summary>A sourced pushable room actor. Story code decides when pressure is admitted and what a settled push unlocks.</summary>
public readonly record struct PushBodyRecipe(byte X, byte Y, byte RadiusX, byte RadiusY, DPad Directions,
    byte PressureUpdates, byte SlideUpdates, ushort SlideSpeed, byte ReachX, byte CenterTolerance, byte MaxPlayerY,
    ushort NativePusherStep = 0);

public enum PushBodyPhase : byte { Still, Sliding, Settled }

/// <summary>Solid actor contact, held pressure and fixed-point displacement, independent of story sequencing.</summary>
public sealed class ScriptedPushBody(PushBodyRecipe recipe)
{
    private DirectionHold _hold = new(recipe.PressureUpdates);
    private int _slide;
    public PushBodyRecipe Recipe { get; } = recipe;
    public PushBodyPhase Phase { get; private set; }
    public ScreenEdge? Direction { get; private set; }
    public bool Pressing { get; private set; }
    public WalkingPosition Position { get; private set; } = new((ushort)(recipe.X << 8), (ushort)(recipe.Y << 8));

    public WalkingPosition Separate(WalkingPosition player)
        => ContactGeometry.Separate(Position, player, Recipe.RadiusY + 6, Recipe.RadiusX + 6);

    /// <summary>Read the player's post-contact sample. A movement command alone is not contact.</summary>
    public bool TryPress(WalkingPosition player, DPad buttons, int facing, bool itemHeld, bool allowed)
    {
        if (Phase != PushBodyPhase.Still)
            return false;
        var px = player.X >> 8;
        var py = player.Y >> 8;
        var dx = px - Recipe.X;
        var dy = py - Recipe.Y;
        var face = (ScreenEdge)facing;
        var button = BlockPushRule.Button(face);
        var pushesAcross = face is ScreenEdge.Left or ScreenEdge.Right;
        var contact = pushesAcross
            ? Math.Abs(dx) >= Recipe.RadiusX + 6 && Math.Abs(dx) <= Recipe.ReachX &&
              Math.Abs(dy) <= Recipe.CenterTolerance && (dx < 0) == (face == ScreenEdge.Right)
            : Math.Abs(dy) >= Recipe.RadiusY + 6 && Math.Abs(dy) <= Recipe.RadiusY + 7 &&
              Math.Abs(dx) <= Recipe.CenterTolerance && (dy < 0) == (face == ScreenEdge.Down);
        Pressing = allowed && !itemHeld && py < Recipe.MaxPlayerY && (buttons & Recipe.Directions & button) != 0 && contact;
        if (!_hold.Advance(Pressing ? face : null))
            return false;

        Direction = face;
        Phase = PushBodyPhase.Sliding;
        return true;
    }

    internal WalkingPosition AdvanceWithPusher(WalkingPosition player)
    {
        if (Phase != PushBodyPhase.Sliding)
            return player;
        var sign = Direction == ScreenEdge.Left ? -1 : 1;
        if (Recipe.NativePusherStep != 0)
        {
            // The player moves first; native contact changes only the integer position.
            player = Separate(player with { X = (ushort)(player.X + sign * Recipe.NativePusherStep) });
        }
        else
            player = player with { X = (ushort)(Position.X - sign * ((Recipe.RadiusX + 6) << 8)) };
        Advance();
        return player;
    }

    public void Advance()
    {
        if (Phase != PushBodyPhase.Sliding)
            return;
        Pressing = false;
        var before = Position;
        _slide++;
        var (dx, dy) = Direction switch
        {
            ScreenEdge.Up => (0, -1), ScreenEdge.Right => (1, 0),
            ScreenEdge.Down => (0, 1), ScreenEdge.Left => (-1, 0),
            _ => throw new InvalidOperationException("A sliding actor needs a direction."),
        };
        var distance = _slide * Recipe.SlideSpeed;
        Position = new((ushort)((Recipe.X << 8) + dx * distance), (ushort)((Recipe.Y << 8) + dy * distance));
        if (_slide != Recipe.SlideUpdates)
            return;

        if (Recipe.NativePusherStep != 0)
        {
            // The final update writes the destination's high byte instead of moving.
            Position = new((ushort)((Position.X & 0xff00) | (before.X & 0xff)),
                (ushort)((Position.Y & 0xff00) | (before.Y & 0xff)));
        }
        Phase = PushBodyPhase.Settled;
    }
}

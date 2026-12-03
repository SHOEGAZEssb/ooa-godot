namespace Oracle.Core;

/// <summary>Whole-pixel waypoints used by the native cutscene walker.</summary>
public readonly record struct AxisWaypoint(bool Horizontal, byte Target);

/// <summary>Source-derived closing program and the movement preset it can call.</summary>
public sealed record EncounterAftermathRecipe(AxisWaypoint[] Path, SceneProgram Program, byte SavedFlag)
{
    public ushort ThanksText => Program.TextIds.First();
    public ushort FarewellText => Program.TextIds.Last();
}

/// <summary>The native preset follows one axis at a time without wall probes.</summary>
internal sealed class ScriptedAxisWalk(AxisWaypoint[] path)
{
    private int _step;
    public bool Complete => _step == path.Length;

    public WalkingPosition Tick(WalkingPosition position, ref byte facing, out byte angle)
    {
        angle = 0xff;
        while (!Complete)
        {
            var step = path[_step];
            var current = step.Horizontal ? position.X : position.Y;
            var difference = step.Target - (current >> 8);
            facing = step.Horizontal ? (byte)(difference <= 0 ? 3 : 1) : (byte)(difference <= 0 ? 0 : 2);
            if (difference == 0)
            {
                _step++;
                continue;
            }

            angle = (byte)(facing << 3);
            var coordinate = (ushort)(current + Math.Sign(difference) * 0x100);
            return step.Horizontal ? position with { X = coordinate } : position with { Y = coordinate };
        }
        return position;
    }
}

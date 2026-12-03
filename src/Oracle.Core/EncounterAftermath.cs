namespace Oracle.Core;

/// <summary>Whole-pixel waypoints used by the native cutscene walker.</summary>
public readonly record struct AxisWaypoint(bool Horizontal, byte Target);

/// <summary>Source-derived closing beats following a cleared encounter.</summary>
public sealed record EncounterAftermathRecipe(byte WaitBeforeLock, byte WaitBeforePath,
    AxisWaypoint[] Path, byte WaitAfterPath, ushort ThanksText, byte WaitBeforeGate,
    byte GateFlag, byte WaitAfterGate, ushort FarewellText, byte AdviceFlag = 0, byte SavedFlag = 0);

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

/// <summary>Pairs shared control, path, text, and tile effects without owning any of their rendering.</summary>
public sealed class EncounterAftermath(EncounterAftermathRecipe recipe)
{
    private enum Beat { WaitingForVictory, BeforeLock, BeforePath, StartPath, Path, RestoreLink, AfterPath,
        Thanks, BeforeGate, AwaitGate, AfterGate, Farewell, Publish, Unlock, Done }

    private Beat _beat;
    private int _remaining;
    private ScriptedAxisWalk? _walk;

    public ushort? Text { get; private set; }
    public bool LocksControl { get; private set; }
    public bool ScriptedWalkActive { get; private set; }
    public bool GateRequested { get; private set; }
    public bool Complete => _beat == Beat.Done;
    public bool StoryPublished => _beat is Beat.Unlock or Beat.Done;
    public byte PastAdvice => (byte)recipe.FarewellText;
    public byte AdviceFlag => recipe.AdviceFlag;
    public byte SavedFlag => recipe.SavedFlag;
    public bool FarewellStarted => _beat is Beat.Farewell or Beat.Publish or Beat.Unlock or Beat.Done;

    internal void Tick(bool victory, byte flags, ref WalkingPosition position, ref byte facing, ref byte angle)
    {
        GateRequested = false;
        switch (_beat)
        {
            case Beat.WaitingForVictory when victory:
                Wait(Beat.BeforeLock, recipe.WaitBeforeLock);
                break;
            case Beat.BeforeLock when --_remaining == 0:
                LocksControl = true;
                Wait(Beat.BeforePath, recipe.WaitBeforePath);
                break;
            case Beat.BeforePath when --_remaining == 0:
                _beat = Beat.StartPath;
                break;
            case Beat.StartPath:
                (_walk, _beat, ScriptedWalkActive) = (new ScriptedAxisWalk(recipe.Path), Beat.Path, true);
                goto case Beat.Path;
            case Beat.Path:
                position = _walk!.Tick(position, ref facing, out angle);
                if (_walk.Complete)
                    _beat = Beat.RestoreLink;
                break;
            case Beat.RestoreLink:
                ScriptedWalkActive = false;
                Wait(Beat.AfterPath, recipe.WaitAfterPath);
                break;
            case Beat.AfterPath when --_remaining == 0:
                (Text, _beat) = (recipe.ThanksText, Beat.Thanks);
                break;
            case Beat.BeforeGate when --_remaining == 0:
                (GateRequested, _beat) = (true, Beat.AwaitGate);
                break;
            case Beat.AwaitGate when (flags & recipe.GateFlag) != 0:
                Wait(Beat.AfterGate, recipe.WaitAfterGate);
                break;
            case Beat.AfterGate when --_remaining == 0:
                (Text, _beat) = (recipe.FarewellText, Beat.Farewell);
                break;
            case Beat.Publish:
                _beat = Beat.Unlock;
                break;
            case Beat.Unlock:
                (LocksControl, _beat) = (false, Beat.Done);
                break;
        }
    }

    public void CloseText()
    {
        Text = null;
        switch (_beat)
        {
            case Beat.Thanks:
                Wait(Beat.BeforeGate, recipe.WaitBeforeGate + 1);
                break;
            case Beat.Farewell:
                _beat = Beat.Publish;
                break;
        }
    }

    private void Wait(Beat beat, int updates) => (_beat, _remaining) = (beat, updates);
}

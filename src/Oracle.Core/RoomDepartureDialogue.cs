namespace Oracle.Core;

/// <summary>A sourced dialogue that plays when Link leaves a scene's interior bounds.</summary>
public readonly record struct RoomDepartureRecipe(ushort Text, byte Left, byte Top, byte Width, byte Height)
{
    internal bool IsOutside(WalkingPosition position)
        => unchecked((byte)((position.X >> 8) - Left)) >= Width ||
           unchecked((byte)((position.Y >> 8) - Top)) >= Height;
}

/// <summary>Delays the room transition until the farewell has finished.</summary>
public sealed class RoomDepartureDialogue(RoomDepartureRecipe recipe)
{
    private enum Beat { Inactive, Watching, ShowNext, Talking, UnlockNext, Unlocked }
    private Beat _beat;

    public ushort? Text => _beat == Beat.Talking ? recipe.Text : null;
    public bool BlocksTransitions => _beat != Beat.Unlocked;

    internal void Tick(bool ready, WalkingPosition position)
    {
        switch (_beat)
        {
            case Beat.Inactive when ready:
                _beat = Beat.Watching;
                break;
            case Beat.Watching when recipe.IsOutside(position):
                // The native branch yields before executing its showtext command.
                _beat = Beat.ShowNext;
                break;
            case Beat.ShowNext:
                _beat = Beat.Talking;
                break;
            case Beat.UnlockNext:
                _beat = Beat.Unlocked;
                break;
        }
    }

    internal void CloseText()
    {
        if (_beat == Beat.Talking)
            _beat = Beat.UnlockNext;
    }
}

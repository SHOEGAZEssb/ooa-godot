
namespace Oracles;

// Original scripts such as spawnChestAfterPuff and greatFairySubid0Script.
// playsound and createpuff each
// return with carry clear; wait installs counter1 on a third script update.
internal sealed class SoundPuffDelayScript(int wait, int cue = SoundId.SndSolvePuzzle)
{
    private int _phase;
    internal int Counter { get; private set; } = -1;
    internal bool Advance(bool triggered,Vector2 position,ICollection<RoomEntitySpawn> spawns,
        Action<int> sound,Action finish, int zHigh = 0, Func<bool>? waitOther = null)
    {
        if (_phase == 0)
        {
            if (!triggered) return false;
            sound(cue); _phase = 1; return false;
        }
        if (_phase == 1)
        {
            spawns.Add(new PuzzlePuffSpawn(position,SoundId.SndPoof,ZHigh:zHigh)); _phase = 2; return false;
        }
        if (_phase == 2) { Counter = wait; _phase = 3; return false; }
        if (Counter > 0 && --Counter != 0) return false;
        // interactionRunScript processes counter2 only after counter1.
        if (waitOther?.Invoke() == true) return false;
        // the caller owns the next source command and its carry semantics.
        finish(); return true;
    }
}

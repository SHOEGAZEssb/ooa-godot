
namespace Oracles;
internal sealed class TimedNayruEffect(NpcCharacter actor, int duration, Vector2 velocity, int soundId)
{
    public NpcCharacter Actor { get; } = actor;
    public int Remaining { get; set; } = duration;
    public Vector2 Velocity { get; } = velocity;
    public int SoundId { get; } = soundId;
    public bool SoundPending { get; set; } = soundId != Oracles.SoundId.MusNone;
}

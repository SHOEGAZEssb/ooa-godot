namespace Oracles;

/// <summary>Rock debris uses the shared native stationary interaction clock and its imported rock graphic.</summary>
internal partial class RockDebrisEffect : StationaryDebrisEffect
{
    internal void Initialize(string assetRoot, Vector2 position,
        int interactionId = Oracles.InteractionId.RockDebris, Action<int>? playSound = null)
        => base.Initialize(assetRoot, position, SoundId.SndBreakRock,
            playSound: playSound, interactionId: interactionId);
}

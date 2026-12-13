namespace Oracles;

/// <summary>Spawn observers borrow references. The world tree owns the effects.</summary>
internal interface ICombatEffectObserver
{
    void OnClinkEffectSpawned(ClinkEffect effect);
}

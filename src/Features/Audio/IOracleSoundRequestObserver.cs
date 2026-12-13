namespace Oracles;

/// <summary>Observers own request history. Production audio retains none.</summary>
internal interface IOracleSoundRequestObserver
{
    void OnSoundRequested(int soundId);
}

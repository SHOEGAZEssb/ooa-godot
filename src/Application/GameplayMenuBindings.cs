
namespace Oracles;

internal sealed record GameplayMenuBindings(
    Func<bool> CanOpen, Func<bool> CanOpenDebug,
    Func<SaveResult> Save, Action Quit, Action Restart,
    Func<bool> CanOpenObjectSpawner);

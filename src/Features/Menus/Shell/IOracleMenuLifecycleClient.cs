
namespace Oracles;

/// <summary>Changes menu content at white while the lifecycle owns the fade and gameplay pause.</summary>
internal interface IOracleMenuLifecycleClient
{
    string MenuName { get; }
    bool CompletesClosingAtWhite => false;
    int OpeningFadeInUpdates => OracleMenuLifecycle.FastFadeUpdates;
    int ClosingFadeUpdates => OracleMenuLifecycle.FastFadeUpdates;
    void OpenAtWhite();
    void CloseAtWhite();
    /// <summary>Runs after pause release or transfer to another menu. Session teardown skips this callback.</summary>
    void LifecycleClosed();
}

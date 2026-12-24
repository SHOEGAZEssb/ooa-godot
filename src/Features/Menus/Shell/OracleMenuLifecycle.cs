
namespace Oracles;

/// <summary>Owns the wOpenedMenuType/wMenuLoadState fade and gameplay pause across menu clients.</summary>
internal sealed class OracleMenuLifecycle : IDisposable
{

    internal const int FastFadeUpdates = 11;

    private readonly FixedUpdateFadeController _fade;
    private readonly GameplayPauseController _pause;
    private readonly Action _roomGraphicsRestored;
    private Func<bool> _beginRoomDarkening = static () => false;
    private Func<bool> _advanceRoomDarkening = static () => false;
    private readonly FixedUpdateClock _updates = new();
    private IOracleMenuLifecycleClient? _owner;
    private PauseLease? _pauseLease;
    private int _repeatKeys;
    private int _repeatCounter;

    internal int DirectionInputWithAutofire()
    {
        int held = 0, pressed = 0;
        Read("move_right", 1);
        Read("move_left", 2);
        Read("move_up", 4);
        Read("move_down", 8);
        // bank0.s:getInputWithAutofire retains these bytes across menus.
        // It advances only when a menu calls its direction handler.
        if ((_repeatKeys & held) == 0) _repeatCounter = 0;
        else if (++_repeatCounter >= 0x28)
        {
            _repeatCounter = (_repeatCounter & 0x1f) | 0x80;
            if ((_repeatCounter & 3) == 0) pressed = held;
        }
        _repeatKeys = held;
        return pressed;

        void Read(string action, int bit)
        {
            if (Input.IsActionPressed(action)) held |= bit;
            if (Input.IsActionJustPressed(action)) pressed |= bit;
        }
    }

    internal Phase CurrentPhase { get; private set; }
    internal int FadeUpdate => _fade.Update;
    internal bool IsActive => _owner is not null;
    internal bool IsIdle => _owner is null;

    internal OracleMenuLifecycle(ColorRect fade, GameplayPauseController pause, Action roomGraphicsRestored)
    {
        _fade = new FixedUpdateFadeController(fade);
        _pause = pause;
        _roomGraphicsRestored = roomGraphicsRestored;
    }

    internal void BindRoomDarkening(Func<bool> begin, Func<bool> advance)
    {
        _beginRoomDarkening = begin;
        _advanceRoomDarkening = advance;
    }

    internal bool IsOwnedBy(IOracleMenuLifecycleClient client) =>
        ReferenceEquals(_owner, client);

    internal bool IsOpenFor(IOracleMenuLifecycleClient client) =>
        ReferenceEquals(_owner, client) && CurrentPhase == Phase.Open;

    internal bool TryBeginOpening(IOracleMenuLifecycleClient client)
    {
        if (_owner is not null)
            return false;
        PauseLease? lease = _pause.TryAcquire(client);
        if (lease is null)
            return false;

        _owner = client;
        _pauseLease = lease;
        CurrentPhase = Phase.OpeningFadeOut;
        _updates.Reset();
        _fade.Begin(Direction.ToWhite);
        return true;
    }

    internal bool TryBeginOpeningFromWhite(IOracleMenuLifecycleClient client)
    {
        if (_owner is not null)
            return false;
        PauseLease? lease = _pause.TryAcquire(client);
        if (lease is null)
            return false;

        _owner = client;
        _pauseLease = lease;
        client.OpenAtWhite();
        CurrentPhase = Phase.OpeningFadeIn;
        _updates.Reset();
        _fade.Begin(Direction.FromWhite);
        return true;
    }

    internal void BeginClosing(IOracleMenuLifecycleClient client)
    {
        RequireOpenOwner(client);
        CurrentPhase = Phase.ClosingFadeOut;
        _updates.Reset();
        _fade.Begin(Direction.ToWhite, client.ClosingFadeUpdates);
    }

    internal void TransferOpening(IOracleMenuLifecycleClient from, IOracleMenuLifecycleClient to)
    {
        RequireOwner(from);
        if (CurrentPhase != Phase.OpeningFadeOut || _pauseLease is null)
            throw new InvalidOperationException("Menu opening can transfer only before reaching white.");
        _pauseLease.Transfer(to);
        _owner = to;
        from.LifecycleClosed();
    }

    /// <summary>
    /// MENU_INVENTORY switches to MENU_SAVEQUIT while already white, then runs
    /// only the common fade-in half of the lifecycle.
    /// </summary>
    internal void BeginFadeInFromWhite(IOracleMenuLifecycleClient client)
    {
        RequireOpenOwner(client);
        CurrentPhase = Phase.OpeningFadeIn;
        _updates.Reset();
        _fade.Begin(Direction.FromWhite);
    }

    internal void OpenImmediately(IOracleMenuLifecycleClient client)
    {
        if (!TryBeginOpening(client))
            throw new InvalidOperationException(
                $"Cannot open {client.MenuName}; another modal owns the menu lifecycle.");
        client.OpenAtWhite();
        _fade.SetTransparent();
        CurrentPhase = Phase.Open;
        _updates.Reset();
    }

    internal void CloseImmediately(IOracleMenuLifecycleClient client)
    {
        RequireOwner(client);
        client.CloseAtWhite();
        _roomGraphicsRestored();
        FinishClosing(client);
    }

    internal void Update(IOracleMenuLifecycleClient client, double delta)
    {
        RequireOwner(client);
        if (CurrentPhase == Phase.Open)
            return;

        int updates = _updates.Consume(delta);
        for (int index = 0; index < updates && _owner is not null; index++)
        {
            switch (CurrentPhase)
            {
                case Phase.OpeningFadeOut:
                    if (!_fade.AdvanceOneUpdate())
                        break;
                    client.OpenAtWhite();
                    CurrentPhase = Phase.OpeningFadeIn;
                    _fade.Begin(Direction.FromWhite, client.OpeningFadeInUpdates);
                    break;

                case Phase.OpeningFadeIn:
                    if (!_fade.AdvanceOneUpdate())
                        break;
                    _fade.SetTransparent();
                    CurrentPhase = Phase.Open;
                    break;

                case Phase.ClosingFadeOut:
                    if (!_fade.AdvanceOneUpdate())
                        break;
                    client.CloseAtWhite();
                    _roomGraphicsRestored();
                    if (client.CompletesClosingAtWhite)
                    {
                        FinishClosing(client);
                        break;
                    }
                    CurrentPhase = Phase.ClosingFadeIn;
                    // fastFadeinFromWhiteToRoom starts at $1e, unlike the
                    // ordinary menu fade-in's $20. Both stop on update 11.
                    _fade.Begin(Direction.FromWhite, initialFadeOffset: 0x1e);
                    break;

                case Phase.ClosingFadeIn:
                    if (!_fade.AdvanceOneUpdate()) break;
                    // Native mode $07 hands a nonzero room darkness parameter
                    // to mode $05. updateMenus still owns the pause until that
                    // palette thread has stopped, not just until white clears.
                    if (_beginRoomDarkening())
                    {
                        _fade.SetTransparent();
                        CurrentPhase = Phase.ClosingRoomDarkening;
                        _advanceRoomDarkening();
                    }
                    else FinishClosing(client);
                    break;

                case Phase.ClosingRoomDarkening:
                    // Palette advances after the menu's admission check. The
                    // update that clears its mode still belongs to the menu.
                    if (!_advanceRoomDarkening()) FinishClosing(client);
                    break;

                case Phase.Open:
                    // a long rendered frame may contain both complete 11-update
                    // fades. Menu-specific input begins on the next rendered
                    // update, matching the ordinary one-update path.
                    return;

                default:
                    throw new InvalidOperationException(
                        $"Menu lifecycle entered invalid timed phase {CurrentPhase}.");
            }
        }
    }

    private void FinishClosing(IOracleMenuLifecycleClient client)
    {
        _fade.SetTransparent();
        CurrentPhase = Phase.Closed;
        _updates.Reset();
        _owner = null;
        PauseLease lease = _pauseLease ??
            throw new InvalidOperationException("The menu lifecycle lost its gameplay pause lease.");
        _pauseLease = null;
        lease.Dispose();
        client.LifecycleClosed();
    }

    public void Dispose()
    {
        // teardown releases ownership without invoking travel, script or save callbacks.
        _owner = null;
        CurrentPhase = Phase.Closed;
        _updates.Reset();
        _pauseLease?.Dispose();
        _pauseLease = null;
    }

    private void RequireOwner(IOracleMenuLifecycleClient client)
    {
        if (!ReferenceEquals(_owner, client))
            throw new InvalidOperationException(
                $"{client.MenuName} attempted to mutate a lifecycle owned by {_owner?.MenuName ?? "none"}.");
    }

    private void RequireOpenOwner(IOracleMenuLifecycleClient client)
    {
        RequireOwner(client);
        if (CurrentPhase != Phase.Open)
            throw new InvalidOperationException(
                $"{client.MenuName} requested an open-state transition during {CurrentPhase}.");
    }
}

internal enum Direction
{
    ToWhite,
    FromWhite
}

internal enum Phase
{
    Closed,
    OpeningFadeOut,
    OpeningFadeIn,
    Open,
    ClosingFadeOut,
    ClosingFadeIn,
    ClosingRoomDarkening
}

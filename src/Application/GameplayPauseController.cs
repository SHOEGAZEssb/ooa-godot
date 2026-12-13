
namespace Oracles;

/// <summary>
/// A pause lease restores prior processing and debug visibility so closing a menu preserves other pauses.
/// </summary>
public sealed class GameplayPauseController : IDisposable
{
    private readonly Player _player;
    private readonly Godot.Label _roomDebug;
    private PauseLease? _activeLease;
    private bool _disposed;

    public bool IsLeased => _activeLease is not null;

    public bool RoomOverlayEnabled => _activeLease?.RoomDebugVisible ?? _roomDebug.Visible;

    public void SetRoomOverlayEnabled(bool enabled)
    {
        // change the lease's restore value without showing the overlay above the menu.
        if (_activeLease is { } lease)
            lease.RoomDebugVisible = enabled;
        else
            _roomDebug.Visible = enabled;
    }

    public GameplayPauseController(Player player, Godot.Label roomDebug)
    {
        _player = player;
        _roomDebug = roomDebug;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _activeLease?.Dispose();
    }

    internal bool IsOwnedBy(object owner) =>
        _activeLease is not null && ReferenceEquals(_activeLease.Owner, owner);

    internal PauseLease? TryAcquire(object owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (_disposed || _activeLease is not null)
            return null;

        PauseLease lease = new PauseLease(
            this,
            owner,
            _player.IsProcessing(),
            _player.IsPhysicsProcessing(),
            _roomDebug.Visible);
        _activeLease = lease;
        _player.SetPhysicsProcess(false);
        _player.SetProcess(false);
        _roomDebug.Visible = false;
        return lease;
    }

    internal void Release(PauseLease lease)
    {
        if (!ReferenceEquals(_activeLease, lease))
            throw new InvalidOperationException("A gameplay pause lease was released by a non-owner.");

        _activeLease = null;
        _player.SetProcess(lease.PlayerProcessEnabled);
        _player.SetPhysicsProcess(lease.PlayerPhysicsProcessEnabled);
        _roomDebug.Visible = lease.RoomDebugVisible;
    }
}

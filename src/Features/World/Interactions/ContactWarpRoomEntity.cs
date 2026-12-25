namespace Oracles;

/// <summary>Native invisible contact warp: initialize, wait for an initial
/// overlap to end, then trigger only on a vulnerable Link contact.</summary>
internal sealed partial class ContactWarpRoomEntity : Node2D, INativeInteractionRoomEntity,
    IFixedRoomEntity, IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity
{
    private readonly RoomEntityManager _owner;
    private readonly int _id, _subId, _sound;
    private readonly Vector2 _radii;
    private readonly Action _initializeTerrain;
    private readonly Func<Warp> _destination;
    private NativeInteractionState _state = null!;

    internal ContactWarpRoomEntity(RoomEntityManager owner, int id, int subId,
        Vector2 position, Vector2 radii, Action initializeTerrain, Func<Warp> destination, int sound)
    {
        _owner = owner;
        _id = id;
        _subId = subId;
        Position = position;
        _radii = radii;
        _initializeTerrain = initializeTerrain;
        _destination = destination;
        _sound = sound;
        Visible = false;
    }

    public Node2D Node => this;
    public bool Finished { get; private set; }
    internal int State => _state is null ? 0 : _state[0x44];
    public bool NativeInitializationPending => !Finished && State == 0;

    public void BindNativeInteractionSlot(int slot)
    {
        _state = new(_owner.RuntimeState, slot);
        _state.Clear();
        _state[0x40] = 1;
        _state[0x41] = _id;
        _state[0x42] = _subId;
        _state.Position = Position;
    }

    public void ReleaseNativeInteractionSlot()
    {
        if (_state is not null && _state[0x41] == _id)
            _state.Clear();
        Finished = true;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        var player = frame.Player;
        switch (State)
        {
            case 0:
                Initialize(player);
                break;
            case 1:
                if (!TouchesLink(player)) _state[0x44] = 2;
                break;
            case 2:
                if (!TouchesLink(player) || !player.NativeObjectVulnerable) return;
                _owner.OnRoomWarpRequested(_destination());
                _owner.OnSoundRequested(_sound);
                Finished = true;
                break;
        }
    }

    private void Initialize(Player player)
    {
        if (State != 0) return;
        _initializeTerrain();
        _state[0x66] = (int)_radii.Y;
        _state[0x67] = (int)_radii.X;
        _state[0x44] = TouchesLink(player) ? 1 : 2;
    }

    private bool TouchesLink(Player player) => NativeLinkObjectContact.TouchingNotDeadOrGrabbing(
        _owner.RuntimeState, player, new Rect2(Position - _radii, _radii * 2), 0);

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns) =>
        ScreenTransitionPresentation.Hidden;

    public ScreenTransitionPresentation PrepareForScreenTransition(Player? player,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (player is not null) Initialize(player);
        return ScreenTransitionPresentation.Hidden;
    }

    public void SetTransitionDrawOffset(Vector2 offset) { }
}

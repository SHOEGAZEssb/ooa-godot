
namespace Oracles;

internal readonly record struct LeverSlidingBlockBehavior(
    int Radius, int DistanceMask, int DistanceShift, Vector2 SquishCenter, int SquishRange);

/// <summary>INTERAC_MISCELLANEOUS_1 $6b:$0d, paired blocks linked to a native lever.</summary>
internal sealed partial class LeverSlidingBlockRoomEntity : NpcCharacter,
    INativeInteractionRoomEntity, IFixedRoomEntity, IRoomBlocker,
    IScreenTransitionPreloadRoomEntity, INativeObjectGraphicsInitialization
{
    private readonly OracleRuntimeState _memory;
    private readonly LeverState _leverState;
    private readonly LeverSlidingBlockBehavior _behavior;
    private readonly int _baseX;
    private readonly bool _movesRight;
    private NativeInteractionState _state = null!;

    public Node2D Node => this;
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    public bool NativeInitializationPending => _state is null || _state[0x44] == 0;
    public byte? PendingGraphicsHeader => NativeInitializationPending
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(Record.Id, Record.SubId) : null;
    public bool BlocksBeforeInteractions => false;
    internal int PullOffset { get; private set; }

    internal LeverSlidingBlockRoomEntity(NpcRecord record, OracleRuntimeState memory,
        LeverState leverState, LeverSlidingBlockBehavior behavior, Color[] palette)
    {
        if (record.Id != 0x6b || record.SubId != 0x0d || record.Var03 is not (0 or 1))
            throw new ArgumentException("Expected a native lever sliding-block placement.", nameof(record));
        _memory = memory;
        _leverState = leverState;
        _behavior = behavior;
        _baseX = record.X;
        _movesRight = record.Var03 != 0;
        Name = $"LeverSlidingBlock_{record.X:x2}";
        ZIndex = ObjectDrawPriority.BehindLinkZIndex;
        Initialize(record, OracleAssetPack.ForGame(memory.Game));
        SetScriptPaletteOverride(palette);
        SetScriptAnimation(record.DownAnimation);
    }

    public void BindNativeInteractionSlot(int slot)
    {
        var position = Position;
        _state = new(_memory, slot);
        _state.Clear();
        _state[0x40] = 1;
        _state[0x41] = Record.Id;
        _state[0x42] = Record.SubId;
        _state.Position = position;
        BindNativeState(_state);
    }

    public void ReleaseNativeInteractionSlot()
    {
        BindNativeState(null);
        _state.Clear();
    }

    private void InitializeState()
    {
        if (!NativeInitializationPending) return;
        _state[0x44] = 1;
        _state[0x43] = _movesRight ? 1 : 0;
        _state[0x7d] = _baseX;
        SetCollisionRadii(_behavior.Radius, _behavior.Radius);
        SetScriptAnimation(Record.DownAnimation);
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns) =>
        PrepareForScreenTransition(null, spawns);

    public ScreenTransitionPresentation PrepareForScreenTransition(Player? player, ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending)
        {
            InitializeState();
            // The original state0 falls through to state1 on this visit,
            // even while later interaction updates are frozen by the scroll.
            if (player is not null) Advance(player);
        }
        return Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        InitializeState();
        Advance(frame.Player);
    }

    private void Advance(Player player)
    {
        if (!player.NativeNormalStateForInteraction) return;
        PullOffset = (_leverState.PullDistance & _behavior.DistanceMask) >> _behavior.DistanceShift;
        if (!_movesRight && PullOffset is 1 or 2 &&
            _memory.ReadField("wLinkInAir") == 0 &&
            Math.Abs(Mathf.FloorToInt(player.Position.Y) - _behavior.SquishCenter.Y) <= _behavior.SquishRange &&
            Math.Abs(Mathf.FloorToInt(player.Position.X) - _behavior.SquishCenter.X) <= _behavior.SquishRange)
            player.ForceSideScrollSquish();

        _state[0x4d] = _baseX + (_movesRight ? PullOffset : -PullOffset);
        ProjectNativePosition();
        AnimateAsNpcOneUpdate(player);
    }

    public bool BlocksLink(Vector2 linkCenter) => !NativeInitializationPending && BlocksLinkCenter(linkCenter);
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);
}

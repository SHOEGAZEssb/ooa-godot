
namespace Oracles;

/// <summary>
/// INTERAC_GREAT_FAIRY $d5:$00. The Temple Secret fairy is marked solid and
/// hidden during room setup, appears after the source puff/wait sequence, then
/// uses the original eight-step signed Z-height cycle.
/// </summary>
internal sealed class GreatFairyRoomEntity
    : NpcCharacterRoomEntityAdapter,
        IFixedRoomEntity,
        IAlwaysUpdateDuringScreenTransitionRoomEntity,
        IUpdatesDuringDialogueRoomEntity,
        IRoomBlocker,
        ITalkTarget,
        IOrdinaryNpcEntity, INativeInteractionRoomEntity, IRoomEntityLifetime,
        INativeObjectGraphicsInitialization
{
    private const int AppearanceWait = 32;
    private const int InitialZ = -16;

    private static readonly int[] ZDeltas =
        [-1, -2, -1, 0, 1, 2, 1, 0];

    private readonly Action<int> _soundRequested;
    private readonly OracleRuntimeState _memory;
    private NativeInteractionState _state = null!;
    private GreatFairyAppearanceState _appearanceState;
    private readonly SoundPuffDelayScript _appearance = new(AppearanceWait, SoundId.SndKillEnemy);
    private int _z = InitialZ;
    private bool _initialized;
    private bool _scrollWaitPending;

    public NpcCharacter Npc => Entity;
    public bool Finished { get; private set; }
    public bool NativeInitializationPending => !_initialized && !Finished;
    public bool RefreshStoryState => !_initialized;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => NativeInitializationPending
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(Entity.Record.Id, Entity.Record.SubId) : null;

    internal GreatFairyRoomEntity(
        NpcCharacter npc,
        Action<int> soundRequested,
        OracleRuntimeState memory)
        : base(RequireGreatFairy(npc), npc.SetTransitionDrawOffset)
    {
        _soundRequested = soundRequested;
        _memory = memory;
        Entity.SetScriptDrawOffset(new Vector2(0, InitialZ));
        Entity.SetScriptVisible(false);
    }

    public void BindNativeInteractionSlot(int slot)
    {
        _state = new(_memory, slot);
        _state.Clear();
        _state[0x40] = 1;
        _state[0x41] = Entity.Record.Id;
        _state[0x42] = Entity.Record.SubId;
        _state.Position = Entity.Position;
    }

    public void ReleaseNativeInteractionSlot() => _state.Clear();

    private void Initialize()
    {
        if (_initialized) return;
        _initialized = true;
        _state[0x40] |= 0x80;
        _state[0x44] = 1;
        _state[0x4f] = InitialZ;
        _state[0x7f] = 6; // TEMPLE_SECRET & $0f
        if (Entity.Active) _state[0x7e] = 1;
    }

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        bool initializing = !_initialized;
        Initialize();
        // The rejected script remains in its state-1 allocation while
        // scrolling. interactionRunScript reports completion on the first
        // normal visit, after returnIfScrollMode01Unset.
        if (!Entity.Active)
        {
            Finished = true;
            return;
        }

        if (_appearanceState == GreatFairyAppearanceState.WaitingToSpawn)
        {
            // State zero starts a scroll wait. State one can resume it only
            // on a normal visit; scriptjump consumes that first visit.
            if (_scrollWaitPending)
            {
                _scrollWaitPending = false;
                return;
            }
            // The normal state-zero handler runs the script once before
            // falling through to state one. Sound and puff each yield.
            if (initializing)
                _appearance.Advance(true, Entity.Position, spawns, _soundRequested,
                    () => _soundRequested(SoundId.MusFairyFountain), _z);
            if (_appearance.Advance(true, Entity.Position, spawns, _soundRequested,
                () => _soundRequested(SoundId.MusFairyFountain), _z))
                _appearanceState = GreatFairyAppearanceState.Appearing;
            return;
        }

        if (_appearanceState == GreatFairyAppearanceState.Appearing)
        {
            // setmusic yields; the next script visit publishes visibility.
            Entity.SetScriptVisible(true);
            _state[0x7e] = 0;
            _appearanceState = GreatFairyAppearanceState.Ready;
        }

        Entity.UpdateNpc(FixedUpdateClock.UpdateDelta, frame.Player.Position);
        if ((frame.Counter & 0x07) != 0)
            return;

        int index = (frame.Counter & 0x38) >> 3;
        _z += ZDeltas[index];
        _state[0x4f] = _z;
        Entity.SetScriptDrawOffset(new Vector2(0, _z));
    }

    public override ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (!_initialized) _scrollWaitPending = true;
        Initialize();
        return ScreenTransitionPresentation.Hidden;
    }

    public void UpdateDuringScreenTransition(RoomEntityFrame frame)
    {
        if (!_initialized) _scrollWaitPending = true;
        Initialize();
        // interactionSetAlwaysUpdateBit retains the object in the update list,
        // but returnIfScrollMode01Unset exits before its script and animation
        // while wScrollMode is the scrolling value.
    }

    public bool BlocksLink(Vector2 linkCenter) =>
        Entity.BlocksLinkCenter(linkCenter);

    public NpcCharacter? FindTalkTarget(Player player) =>
        _appearanceState == GreatFairyAppearanceState.Ready &&
        Entity.CanTalkTo(player)
            ? Entity
            : null;

    private static NpcCharacter RequireGreatFairy(NpcCharacter npc)
    {
        if (npc.Record is not
            {
                Group: 0,
                Room: 0x83,
                Id: AgesInteractionId.GreatFairy,
                SubId: 0x00,
                Var03: 0x00,
                Implementation:
                    NpcImplementationClassification.SpecializedNative
            })
        {
            throw new InvalidOperationException(
                $"NPC {npc.Record.Group:x1}:{npc.Record.Room:x2} " +
                $"${npc.Record.Id:x2}:${npc.Record.SubId:x2} " +
                "cannot use the Temple Secret Great Fairy adapter.");
        }
        return npc;
    }
}

internal enum GreatFairyAppearanceState
{
    WaitingToSpawn,
    Appearing,
    Ready
}

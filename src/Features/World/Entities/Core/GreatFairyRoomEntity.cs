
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
    private int _appearanceCounter;
    private int _z = InitialZ;
    private bool _initialized;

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
            _appearanceState = GreatFairyAppearanceState.Appearing;
            _appearanceCounter = AppearanceWait;
            _soundRequested(SoundId.SndKillEnemy);
            spawns.Add(new PuzzlePuffSpawn(
                Entity.Position, SoundId.SndPoof));
            return;
        }

        if (_appearanceState == GreatFairyAppearanceState.Appearing)
        {
            _appearanceCounter--;
            if (_appearanceCounter != 0)
                return;

            _soundRequested(SoundId.MusFairyFountain);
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
        Initialize();
        return ScreenTransitionPresentation.Hidden;
    }

    public void UpdateDuringScreenTransition(RoomEntityFrame frame)
    {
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


namespace Oracles;

// INTERAC $20: state0 runs the script but ignores its end carry.
internal sealed partial class SharedDungeonScriptRoomEntity : Node2D,
    IRoomEntity, IFixedRoomEntity, IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
    IAlwaysUpdateDuringScreenTransitionRoomEntity, INativeInteractionSlotBinding, INativeInteractionCounter2RoomEntity
{
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    private CutsceneCommandRunner _script = null!;
    private NativeInteractionState? _state;
    private readonly IReadOnlyList<CutsceneCommand> _commands;
    private readonly OracleRuntimeState _runtime;
    private readonly Func<bool> _textActive;
    private bool _initialized;
    internal bool ScriptStopped { get; private set; }
    internal bool ScriptBlocked { get; private set; }
    internal Func<int> Torches { get; }
    internal Func<int> EnemyCount { get; }
    internal Func<int, bool> RoomFlag { get; }
    internal Action<int> SetRoomFlag { get; }
    internal Action<int> Sound { get; }
    internal Action<string> NativeHandler { get; }
    internal Action<CutsceneSpawnItemCommand> SpawnItem { get; }
    internal int Counter => _script.Counter;
    internal DungeonObjectRecord Record { get; }
    internal bool Initialized => _initialized;
    internal int NativeCounter1 => _script.NativeCounter1;
    internal int NativeCounter2 => _state![0x47];
    public Node2D Node => this;
    public bool Finished { get; private set; }
    public bool UpdatesDuringDialogue => !_initialized;
    public bool UpdatesDuringRoomEntityFreeze => !_initialized;

    internal SharedDungeonScriptRoomEntity(DungeonObjectRecord record, IReadOnlyList<CutsceneCommand> commands,
        OracleRuntimeState runtime, Func<bool> textActive, Func<int> torches, Func<int> enemyCount,
        Func<int, bool> roomFlag, Action<int> setRoomFlag, Action<int> sound, Action<CutsceneSpawnItemCommand> spawnItem, Action<string> nativeHandler)
    {
        Record = record;
        Name = $"SharedDungeonScript_{record.SubId:x2}"; Visible = false; Position = record.Position;
        _runtime = runtime; _textActive = textActive; Torches = torches; EnemyCount = enemyCount;
        RoomFlag = roomFlag; SetRoomFlag = setRoomFlag; Sound = sound; NativeHandler = nativeHandler; SpawnItem = spawnItem;
        _commands = commands;
    }

    public void BindNativeInteractionSlot(int slot)
    {
        _state = new(_runtime, slot);
        _state.Clear();
        _state[0x40] = 1;
        _state[0x41] = Record.Id;
        _state[0x42] = Record.SubId;
        _state.Position = Record.Position;
        _script = new(new SharedDungeonScriptHost(this), _state);
    }

    public void ReleaseNativeInteractionSlot()
    {
        // Retire the bound bytes before another interaction can reuse
        // this page during the same pass.
        if (_state is null) return;
        _script.Clear();
        _state.Clear();
        _state = null;
    }

    public void WriteCounter2Alias(int value)
    {
        // interactionSetScript resets an inherited alias on initialization.
        if (_state is not null) _state[0x47] = value;
    }

    internal void ApplyCounter2Motion(int speed, int angle)
    {
        // interactionRunScript invokes objectApplySpeed only while counter2
        // remains nonzero. Its physical position is shared with the host.
        var position = _state!.Position;
        NativeObjectMovement.ApplySpeed(_runtime, ref position, speed, angle);
        _state.Position = position;
        Position = position;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Advance(frame.Player.IsDying);
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns) =>
        throw new InvalidOperationException("INTERAC $20 preload requires Link's live death state.");
    public ScreenTransitionPresentation PrepareForScreenTransition(Player? player, ICollection<RoomEntitySpawn> spawns)
    {
        if (player is null) throw new InvalidOperationException("INTERAC $20 preload requires Link's live death state.");
        if (!_initialized) Advance(player.IsDying);
        return ScreenTransitionPresentation.Hidden;
    }
    public void UpdateDuringScreenTransition(RoomEntityFrame frame) { if (!_initialized) Finish(); }
    public void SetTransitionDrawOffset(Vector2 offset) { }
    internal void EndScript() => ScriptStopped = true;

    private void Finish()
    {
        ReleaseNativeInteractionSlot();
        Finished = true;
    }

    private void Advance(bool deathTriggered)
    {
        if (Finished) return;
        bool initializing = !_initialized;
        if (initializing)
        {
            _initialized = true;
            _state![0x44] = 1;
            _script.Start(_commands);
            _runtime.SetWramByte(0xcfc1, 0); _runtime.SetWramByte(0xcfc2, 0);
        }
        ScriptBlocked = deathTriggered || _textActive();
        if (ScriptBlocked) return;
        if (ScriptStopped)
        {
            // State0 ignored scriptend carry. The next actual interpreter
            // visit still honors either counter before state1 deletes.
            if (_state![0x46] != 0 && --_state[0x46] != 0) return;
            if (_state[0x47] != 0)
            {
                if (--_state[0x47] != 0) ApplyCounter2Motion(_state[0x50], _state[0x49]);
                return;
            }
            Finish();
            return;
        }
        _script.AdvanceFrame();
        if (ScriptStopped && !initializing) Finish();
    }
}

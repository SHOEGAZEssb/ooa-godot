
namespace Oracles;

/// <summary>INTERAC $20 trigger predicate followed by the shared spawnChestAfterPuff script.</summary>
internal sealed partial class DungeonTriggerChestScriptRoomEntity : Node2D,
    IRoomEntity, IFixedRoomEntity, IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
    IAlwaysUpdateDuringScreenTransitionRoomEntity, INativeInteractionCounter2RoomEntity
{
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    private readonly OracleRuntimeState _runtime;
    private readonly Func<int> _triggers;
    private readonly Func<bool> _itemFlag, _scriptSuspended;
    private readonly Action<int> _sound;
    private readonly Action _writeChest;
    private readonly int _expected;
    private readonly TriggerPredicate _predicate;
    private readonly SoundPuffDelayScript _script;
    private bool _initialized, _itemChecked, _triggerChecked, _scriptStopped;
    public Node2D Node => this;
    public bool Finished { get; private set; }
    public bool UpdatesDuringDialogue => !_initialized;
    public bool UpdatesDuringRoomEntityFreeze => !_initialized;
    internal int Counter => _script.Counter;
    internal int NativeCounter1 => Math.Max(0, _script.Counter);
    internal int Counter2Alias { get; private set; }
    public void WriteCounter2Alias(int value) => Counter2Alias = unchecked((byte)value);

    private bool ConsumeCounter2()
    {
        if (Counter2Alias == 0) return false;
        Counter2Alias--;
        return true;
    }
    internal bool Initialized => _initialized;
    internal int Id => InteractionId.DungeonScript;
    internal int SubId { get; }
    internal int PackedPosition => ((int)Position.Y >> 4) * 16 + ((int)Position.X >> 4);
    internal int TriggerParameter => _expected;
    internal TriggerPredicate Predicate => _predicate;

    internal DungeonTriggerChestScriptRoomEntity(Vector2 position,OracleRuntimeState runtime,
        int expected,int wait,Func<int> triggers,Func<bool> itemFlag,Func<bool> scriptSuspended,
        Action<int> sound,Action writeChest, TriggerPredicate predicate = TriggerPredicate.Exact, int subId = 0)
    {
        Position = position; Visible = false; Name = "DungeonTriggerChestScript";
        _runtime = runtime; _expected = expected; _predicate = predicate; SubId = subId;
        _script = new(wait); _triggers = triggers;
        _itemFlag = itemFlag; _scriptSuspended = scriptSuspended; _sound = sound; _writeChest = writeChest;
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
        => throw new InvalidOperationException("INTERAC $20 chest preload requires Link's live death-trigger state.");

    public ScreenTransitionPresentation PrepareForScreenTransition(Player? player,ICollection<RoomEntitySpawn> spawns)
    {
        if (player is null) throw new InvalidOperationException("INTERAC $20 chest preload requires Link's live death-trigger state.");
        if (!_initialized) Advance(spawns,player.IsDying);
        return ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns) => Advance(spawns,frame.Player.IsDying);

    public void UpdateDuringScreenTransition(RoomEntityFrame frame)
    {
        if (!_initialized) Finished = true; // interactionDeleteAndRetIfEnabled02.
    }

    private void Advance(ICollection<RoomEntitySpawn> spawns,bool deathTriggered)
    {
        if (Finished) return;
        bool initializing = !_initialized;
        if (!_initialized)
        {
            _initialized = true;
            Counter2Alias = 0; // interactionSetScript resets both counters.
            _runtime.SetWramByte(0xcfc1,0); _runtime.SetWramByte(0xcfc2,0);
        }
        if (deathTriggered || _scriptSuspended()) return;
        if (_script.Counter <= 0 && ConsumeCounter2()) return;
        if (_scriptStopped) { Finished = true; return; }
        if (!_itemChecked)
        {
            _itemChecked = true;
            if (_itemFlag())
            {
                // state0 ignores the script-end carry; its installed
                // stubScript is deleted by the next eligible state1 pass.
                _scriptStopped = initializing; Finished = !initializing; return;
            }
        }
        if (!_triggerChecked)
        {
            bool matched = _predicate switch
            {
                TriggerPredicate.Exact => _triggers() == _expected,
                TriggerPredicate.BitSet when _expected is >= 0 and <= 7 =>
                    (_triggers() & (1 << _expected)) != 0,
                _ => throw new InvalidOperationException($"INTERAC $20 unsupported trigger predicate {_predicate}:{_expected}.")
            };
            if (!matched) return;
            _triggerChecked = true;
            // checkmemoryeq yields on equality. checkflagset instead returns
            // carry set, so its scriptjump and playsound run on this visit.
            if (_predicate == TriggerPredicate.Exact) return;
        }
        Finished = _script.Advance(true,Position,spawns,_sound,_writeChest, waitOther: ConsumeCounter2);
    }

    public void SetTransitionDrawOffset(Vector2 offset) { }
}

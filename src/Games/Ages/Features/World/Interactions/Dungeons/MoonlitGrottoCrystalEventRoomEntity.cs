namespace Oracles;

/// <summary>INTERAC_DUNGEON_EVENTS $21:$0d dispatches the imported crystal scripts.</summary>
internal sealed partial class MoonlitGrottoCrystalEventRoomEntity : Node2D,
    IRoomEntity, IFixedRoomEntity, IPlayerRestriction, IRoomEntityUpdateFreeze, IRoomEntityLifetime,
    IScreenTransitionPreloadRoomEntity, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyList<CutsceneCommand>> Programs =
        CutsceneCommandCatalog.LoadPrograms(AgesGameContent.AssetRoot + "cutscenes/moonlit_grotto_crystal_commands.tsv");
    private readonly DungeonMechanicDatabaseRecord _record;
    private readonly DungeonMechanicDatabase _data;
    private readonly OracleSaveData? _save;
    private readonly OracleRuntimeState _runtime;
    private readonly NativeScriptInputControl _input;
    private readonly CutsceneCommandRunner _script;
    private readonly Action<int> _playSound;
    private readonly Action<int> _shakeHorizontal;
    private readonly Action<int> _shakeMagnitude;
    private readonly Action<int, string, Vector2> _showText;
    private readonly Func<bool> _dialogueOpen;
    private byte _observedSwitchState;
    private Player? _link;
    private Vector2 _dialoguePosition;

    public Node2D Node => this;
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    public bool DisablesSword => RestrictsPlayer;
    public bool DisablesItems => RestrictsPlayer;
    public bool DisablesMovement => RestrictsPlayer;
    public bool DisablesMenus => RestrictsPlayer;
    public bool DisablesScreenTransitions => RestrictsPlayer;
    internal bool RestrictsPlayer { get; private set; }
    public bool FreezesRoomEntities => RestrictsPlayer;
    public bool FreezesInteractions => false;
    internal int NativeState { get; private set; }
    internal int NativeCounter2 => _observedSwitchState;
    public bool Finished { get; private set; }
    public bool UpdatesDuringDialogue => NativeState == 0;
    public bool UpdatesDuringRoomEntityFreeze => NativeState == 0;
    internal int Counter => _script.Counter;
    internal int NativeCounter1 => _script.NativeCounter1;
    internal bool ScriptComplete => !_script.Active;

    internal MoonlitGrottoCrystalEventRoomEntity(
        DungeonMechanicDatabaseRecord record, DungeonMechanicDatabase data,
        OracleSaveData? save, OracleRuntimeState runtime, Action<int> playSound,
        Action<int> shakeHorizontal, Action<int> shakeMagnitude,
        Action<int, string, Vector2> showText, Func<bool> dialogueOpen)
    {
        if (record.Id != AgesInteractionId.DungeonEvents || record.SubId != 0x0d)
            throw new ArgumentOutOfRangeException(nameof(record));
        _record = record;
        _data = data;
        _save = save;
        _runtime = runtime;
        _input = new(runtime);
        _script = new(new ScriptHost(this));
        _playSound = playSound;
        _shakeHorizontal = shakeHorizontal;
        _shakeMagnitude = shakeMagnitude;
        _showText = showText;
        _dialogueOpen = dialogueOpen;
        Visible = false;
        Name = $"MoonlitCrystalEvent_{record.Room:x2}";
    }

    private void Initialize()
    {
        if (NativeState != 0 || Finished) return;
        // interaction21_subid0d state0 deletes an already-completed event
        // only after its physical slot has been allocated and admitted.
        if (_save?.HasGlobalFlag(_data.MoonlitGlobalFlag) == true ||
            _save?.HasRoomFlag(_record.Group, _record.Room, (byte)_data.MoonlitRoomFlag) == true)
        {
            Finished = true;
            return;
        }
        _observedSwitchState = _runtime.ReadWramByte(AgesGameContent.SwitchStateAddress);
        NativeState = 1;
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Initialize();
        return ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        _link = frame.Player;
        if (Finished) return;
        switch (NativeState)
        {
            case 0:
                Initialize();
                break;
            case 1:
                if (_runtime.ReadWramByte(AgesGameContent.SwitchStateAddress) == _observedSwitchState || frame.Player.IsDying)
                    return;
                RestrictsPlayer = true;
                _input.SetDisabledObjects(1);
                _input.SetMenuDisabled(1);
                _input.SetScreenTransitionsDisabled(1);
                _input.SetWarpTilesDisabled(1);
                _dialoguePosition = frame.Player.Position;
                NativeState = 2;
                StartScript("moonlitGrottoScript_brokeCrystal");
                _script.AdvanceFrame();
                break;
            case 2:
                _script.AdvanceFrame();
                break;
            case 3:
                if ((_runtime.ReadWramByte(AgesGameContent.SwitchStateAddress) & _data.MoonlitAllCrystalsMask) == _data.MoonlitAllCrystalsMask)
                {
                    _shakeMagnitude(2);
                    NativeState = 2;
                    _runtime.SetWramByte(AgesGameContent.SpinnerStateAddress, 0);
                    StartScript("moonlitGrottoScript_brokeAllCrystals");
                }
                else ReleaseControl();
                break;
            default:
                throw new InvalidOperationException($"Unexpected crystal interaction state {NativeState}.");
        }
    }

    private void StartScript(string program)
    {
        // interactionSetScript resets both physical counters. The runner
        // resets its wait counter; the state-one switch snapshot owns counter2.
        _observedSwitchState = 0;
        _script.Start(Programs[program]);
    }

    private void ReleaseControl()
    {
        _input.Cancel();
        RestrictsPlayer = false;
    }

    public void SetTransitionDrawOffset(Vector2 offset) { }
    public void OnRetired()
    {
        _script.Clear();
        ReleaseControl();
    }

    private sealed class ScriptHost(MoonlitGrottoCrystalEventRoomEntity owner) : CutsceneCommandHost
    {
        public override bool DialogueOpen => owner._dialogueOpen();
        public override bool ScriptExecutionBlocked => DialogueOpen || owner._link!.IsDying;
        public override void SetInputEnabled(bool enabled) => owner._input.SetEnabled(owner._link!, enabled);
        public override void PlaySound(int sound) => owner._playSound(sound);
        public override void ShowText(int textId, string message) => owner._showText(textId, message, owner._dialoguePosition);
        public override void OrRoomFlag(int flag) => owner._save?.SetRoomFlag(owner._record.Group, owner._record.Room, (byte)flag);
        public override void SetGlobalFlag(int flag) => owner._save?.SetGlobalFlag(flag);
        public override void RunNativeHandler(string handler)
        {
            if (handler.StartsWith("ShakeScreen", StringComparison.Ordinal) &&
                int.TryParse(handler.AsSpan("ShakeScreen".Length), out int frames))
            {
                owner._shakeHorizontal(frames);
                return;
            }
            switch (handler)
            {
                case "CompleteFirst":
                    owner.NativeState = 3;
                    break;
                case "ReleaseControl":
                    owner.ReleaseControl();
                    break;
                default:
                    throw UnsupportedCommand($"crystal script handler '{handler}'");
            }
        }
        public override void ScriptEnded() { }
    }
}

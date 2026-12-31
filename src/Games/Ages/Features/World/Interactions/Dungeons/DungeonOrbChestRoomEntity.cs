
namespace Oracles;

internal sealed partial class DungeonOrbChestRoomEntity : Node2D, IRoomEntity, IFixedRoomEntity, IRoomEntityLifetime,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, IScreenTransitionPreloadRoomEntity,
    IAlwaysUpdateDuringScreenTransitionRoomEntity, INativeInteractionCounter2RoomEntity
{
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    private readonly OracleRuntimeState _runtime;
    private readonly Action<int> _sound;
    private readonly Action _writeChest;
    private readonly Func<bool> _textActive;
    private readonly Func<bool> _itemFlag;
    private readonly int _mask;
    private readonly SoundPuffDelayScript _script;
    private bool _initialized, _itemChecked, _scriptStopped;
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
    internal DungeonObjectRecord Record { get; }
    internal DungeonOrbChestRoomEntity(DungeonObjectRecord record,OracleRuntimeState runtime,
        Action<int> sound,Func<bool> textActive,Func<bool> itemFlag,Action writeChest)
    {
        var table = GeneratedTable.Load(AgesGameContent.AssetRoot + "objects/orb_chest_scripts.tsv",
            new GeneratedTableSchema("orb chest scripts", GeneratedTableKeySemantics.Unique,
                ["subid", "mask", "wait", "source"], ["subid"], headerRequired: true));
        if (table.Rows.Count != 2 || record.SubId is not (2 or 3)) throw new InvalidOperationException($"Unknown orb script at {record.Source}.");
        var row = table.Rows[record.SubId - 2];
        if (row.HexByte(0) != record.SubId) throw row.Invalid(0, "ordered dungeon04 script subids02/03");
        Record = record;
        _mask = row.HexByte(1); _script = new(row.UnsignedDecimal(2));
        _runtime = runtime; _sound = sound; _textActive = textActive; _itemFlag = itemFlag; _writeChest = writeChest; Position = record.Position;
        Visible = false;
    }
    public void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns) => Advance(spawns,frame.Player.IsDying);
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
        => throw new InvalidOperationException("INTERAC$20 orb chest preload requires Link's live death-trigger state.");
    public ScreenTransitionPresentation PrepareForScreenTransition(Player? player,ICollection<RoomEntitySpawn> spawns)
    {
        if (player is null) throw new InvalidOperationException("INTERAC$20 orb chest preload requires Link's live death-trigger state.");
        if (!_initialized) Advance(spawns,player.IsDying);
        return ScreenTransitionPresentation.Hidden;
    }
    public void UpdateDuringScreenTransition(RoomEntityFrame frame)
    {
        // pending outgoing state0 reaches interactionDeleteAndRetIfEnabled02;
        // initialized ordinary interactions are retained until bulk clearing.
        if (!_initialized) Finished = true;
    }
    private void Advance(ICollection<RoomEntitySpawn> spawns,bool deathTriggered)
    {
        if (Finished) return;
        bool initializing = !_initialized;
        if (!_initialized)
        {
            _initialized = true;
            Counter2Alias = 0; // interactionSetScript resets both wait registers.
            _runtime.SetWramByte(0xcfc1, 0); _runtime.SetWramByte(0xcfc2, 0);
        }
        if (deathTriggered || _textActive()) return;
        if (_script.Counter <= 0 && ConsumeCounter2()) return;
        if (_scriptStopped) { Finished = true; return; }
        if (!_itemChecked)
        {
            _itemChecked = true;
            if (_itemFlag())
            {
                // state0 tail-jumps to interactionRunScript without checking
                // carry. stopifitemflagset installs stubScript; state1 deletes
                // it on the next eligible update, even if the flag changes.
                _scriptStopped = initializing; Finished = !initializing; return;
            }
        }
        Finished = _script.Advance((_runtime.ReadField("wToggleBlocksState")&_mask) != 0,
            Position,spawns,_sound,_writeChest, waitOther: ConsumeCounter2);
    }
    public void SetTransitionDrawOffset(Vector2 offset) { }
}


namespace Oracles;

/// <summary>INTERAC_MISCELLANEOUS_1 $6b:$0f and its native simple script.</summary>
internal sealed partial class NuunBridgeRoomEntity : DungeonMechanicRoomEntity,
    IFixedRoomEntity, IRoomEntityLifetime, IPlayerRestriction, IRoomEntityUpdateFreeze,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    private readonly DungeonMechanicDatabaseRecord _record;
    private readonly OracleSaveData _save;
    private readonly OracleRuntimeState _runtime;
    private readonly SimpleScriptRunner _script;
    private int _state;
    private int _counter;
    public bool Finished { get; private set; }
    public bool UpdatesDuringDialogue => _state == 0;
    public bool UpdatesDuringRoomEntityFreeze => _state == 0;
    public bool DisablesSword => _state == 2 && !Finished;
    public bool DisablesMovement => DisablesSword;
    public bool DisablesItems => DisablesSword;
    public bool DisablesMenus => DisablesSword;
    public bool DisablesScreenTransitions => DisablesSword;
    public bool FreezesRoomEntities => DisablesSword;

    internal NuunBridgeRoomEntity(DungeonMechanicDatabaseRecord record, OracleRoomData room,
        OracleSaveData save, OracleRuntimeState runtime, Func<long> tick,
        Action tileChanged, Action<int> sound, Func<byte,byte,bool> setTile) : base(record, "NuunBridgeController", NativeObjectPool.Interaction)
    {
        _record = record;
        _save = save;
        _runtime = runtime;
        _script = new SimpleScriptRunner(room, "nuun_bridge_commands", tick, tileChanged, sound, setTile);
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished)
            return;
        if (_state == 0)
        {
            _state = 1;
            if (_save.HasRoomFlag(_record.Group, _record.Room, OracleSaveData.RoomFlag40))
                Finished = true;
            else
                spawns.Add(new DungeonSwitchSpawn(_record with { Id = InteractionId.Puff, SubId = _record.Parameter }));
            return;
        }
        if (_state == 1)
        {
            if (_runtime.ReadWramByte(AgesGameContent.SwitchStateAddress) != 0)
            {
                _save.SetRoomFlag(_record.Group, _record.Room, OracleSaveData.RoomFlag40);
                _state = 2;
            }
            return;
        }
        // The native counter branch returns even on the update reaching zero.
        if (_counter != 0)
        {
            _counter--;
            return;
        }
        Finished = _script.Advance(out _counter);
    }
}

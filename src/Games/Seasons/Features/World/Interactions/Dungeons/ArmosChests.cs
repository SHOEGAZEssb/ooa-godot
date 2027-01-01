namespace Oracles;

// INTERAC $62 uses the order written by enemyCode1d, including simultaneous kills in slot order.
internal sealed partial class ArmosChests : Node2D, IRoomEntity, IFixedRoomEntity, IRoomEntityLifetime
{
    private const int Progress = 0xcfd8, Failed = 0xcfd9, StatueCount = 4;
    private readonly SeasonsGameplaySession _session;
    private readonly Action<byte, byte> _setTile;
    private readonly int _index;
    private readonly byte _tile;
    private int _state, _wait;
    public Node2D Node => this;
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    public bool Finished { get; private set; }

    internal ArmosChests(SeasonsGameplaySession session, Action<byte, byte> setTile, int index = -1, byte tile = 0)
    {
        _session = session;
        _setTile = setTile;
        _index = index;
        _tile = tile;
        Position = new((tile & 15) * 16 + 8, (tile & 0xf0) + 8);
    }

    public void SetTransitionDrawOffset(Vector2 offset) { }
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        var memory = _session.Memory;
        var owner = _session.Entities;
        if (_index < 0)
        {
            if (_state == 0)
            {
                if (_session.Save.HasRoomFlag(_session.Rooms.ActiveGroup, _session.RoomId, OracleSaveData.RoomFlagItem))
                {
                    Finished = true;
                    return;
                }
                memory.SetField("wcca1", 1);
                memory.SetWramByte(Progress, 0);
                memory.SetWramByte(Failed, 0);
                _state++;
            }
            if (owner.RoomEnemyCount != 0) return;
            for (int i = 0; i < StatueCount && owner.InteractionSlots.FindFree() >= 0; i++)
                owner.AddEntity(new ArmosChests(_session, _setTile, i, memory.ReadWramByte(ArmosCharacter.KillOrder + i)));
            Finished = true;
            return;
        }

        switch (_state)
        {
            case 0:
                owner.TryCreatePuzzlePuff(Position);
                _wait = 30;
                _state++;
                goto case 1;
            case 1:
                if (--_wait != 0) return;
                _setTile(_tile, ChestDatabase.ClosedTile);
                _state++;
                break;
            case 4:
                if (--_wait != 0) return;
                owner.TryCreatePuzzlePuff(Position);
                if (!owner.CanAllocateEnemies(1)) { _wait = 256; return; }
                if (!owner.TrySpawnEnemy(EnemyId.Whisp, 0, Position, "interactionCode62@subid1", out string error))
                    throw new InvalidOperationException(error);
                _setTile(_tile, 0xa0);
                Finished = true;
                return;
        }
        if (memory.ReadWramByte(Failed) != 0)
        {
            _state = 4;
            _wait = 60;
            return;
        }
        if (_state == 3) return;
        LinkObjectBlocking.PreventPassing(frame.Player, Position, 4, 6);
        if (memory.ReadField("wcca2") != _tile || _tile == 0) return;
        if (memory.ReadWramByte(Progress) != _index)
        {
            _session.Sound.PlaySound(SoundId.SndError);
            memory.SetWramByte(Failed, 1);
            return;
        }
        memory.SetWramByte(Progress, (byte)(_index + 1));
        var rewards = UnicornsCaveData.Shared.Values("interactionCode62@subid1@table_504b", StatueCount * 2);
        _session.Interactions.RaiseScriptedChestReward(_tile, rewards[_index * 2], rewards[_index * 2 + 1]);
        _state = 3;
    }
}

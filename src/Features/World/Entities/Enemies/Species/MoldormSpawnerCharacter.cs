
namespace Oracles;

internal partial class MoldormSpawnerCharacter : EnemyCharacter
{
    internal override bool InitializationPending => State == 0;

    private OracleRoomData _room = null!;
    private OracleRandom _random = null!;
    private Func<int, bool> _slots = null!;
    private Action<MoldormCharacter> _killParts = null!;
    private Action<int> _sound = null!;
    private EnemyCombatSourceDescriptor _source;
    private MoldormCharacter _head = null!;
    internal int State { get; private set; }
    internal bool CountsAsEnemy => _source.CountsAsEnemy && !IsDead;
    internal EnemyCombatSourceDescriptor Source => _source;
    internal override bool CollisionEnabled => false;

    internal void Initialize(ImportedEnemyDefinition record, OracleRoomData room,
        Vector2 position, OracleRandom random, EnemyCombatSourceDescriptor source,
        Func<int, bool> slots, Action<MoldormCharacter> killParts, Action<int> sound)
    {
        AssetRoot = record.AssetRoot;
        _room = room; _random = random; _source = source;
        _slots = slots; _killParts = killParts; _sound = sound;
        InitializeEnemy(position, EnemyCharacterConfiguration.FromImported(record), deferNativeInitialization: true);
        Visible = false; ZIndex = ObjectDrawPriority.BehindLinkZIndex;
    }

    internal void UpdateFrame(ICollection<RoomEntitySpawn> spawns, byte? parentEnabled)
    {
        if (IsDead) return;
        if (State == 0) { ConsumeNativeStandardInit(_random); State = 1; }
        if (!_slots(3)) { Visible = true; return; }
        // moldorm_state1 transfers the spawner's actual enabled byte only
        // to the head; each counted tail retains getFreeEnemySlot's $01.
        for (int subid = 1; subid <= 3; subid++)
            spawns.Add(new MoldormChildSpawn(this, subid, subid == 1 ? parentEnabled : (byte)1));
        Finish(); // count transfers to head; tails acquire two additional counts.
    }

    internal IRoomEntity CreateChild(int subid)
    {
        var definition = EnemyDefinitionDatabase.For(AssetRoot).Get(EnemyId.Moldorm, subid);
        if (subid == 1)
        {
            _head = new MoldormCharacter { Name = "MoldormHead", ZIndex = ObjectDrawPriority.BehindLinkZIndex, KillRelatedParts = _killParts };
            _head.Initialize(definition, _room, Position.Floor(), _random);
            return new MoldormRoomEntity(_head, _source with { SubId = 1 }, _sound);
        }
        var tail = new MoldormTailCharacter { Name = $"MoldormTail{subid - 1}", Head = _head };
        tail.Initialize(definition, _room, Position.Floor(), _random, subid == 2 ? _head : _head.Tail1!);
        if (subid == 2) _head.Tail1 = tail;
        else _head.Tail2 = tail;
        return new MoldormTailRoomEntity(tail, _source with { SubId = subid, ObjectFlags = 0, KillableEnemyIndex = 0 }, _sound);
    }
}

internal sealed record MoldormChildSpawn(MoldormSpawnerCharacter Spawner, int SubId, byte? NativeEnabled) : RoomEntitySpawn;

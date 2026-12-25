
namespace Oracles;

/// <summary>
/// INTERAC_MISCELLANEOUS_2 $dc:$00. Its ROOMFLAG_ITEM predicate is checked
/// before the exact two-torch count, and it deletes itself after creating the
/// falling Graveyard Key interaction.
/// </summary>
internal sealed partial class DarkRoomRewardRoomEntity : StaticTreasureProducerRoomEntity
{
    private readonly DarkRoomDatabaseRecord _record;
    private readonly DarkRoomDatabase _data;
    private readonly DarkRoomState _state;
    private readonly OracleSaveData? _save;
    private readonly RoomEntityManager _world;

    internal DarkRoomRewardRoomEntity(
        DarkRoomDatabaseRecord record,
        DarkRoomDatabase data,
        DarkRoomState state,
        OracleSaveData? save,
        RoomEntityManager world) : base(new(record.X, record.Y))
    {
        if (record is not
            { Kind: DarkRoomDatabaseObjectKind.Reward, Id: 0xdc, SubId: 0x00 })
        {
            throw new ArgumentOutOfRangeException(nameof(record));
        }
        _record = record;
        _data = data;
        _state = state;
        _save = save;
        _world = world;
        Name = $"DarkRoomReward_{record.Order}";
    }

    private bool AlreadyCollected => _save?.HasRoomFlag(
        _record.Group, _record.Room, OracleSaveData.RoomFlagItem) == true;

    protected override bool ReadyToProduce => AlreadyCollected || _state.LitCount == _record.RequiredCount;

    protected override void Produce()
    {
        if (AlreadyCollected) return;
        // The shared producer retains its native interaction slot until this
        // checked allocation completes, so a later child can run this visit.
        _world.TryCreateGroundTreasure(new GroundTreasureGrantRequest(
            _record.Group,
            _record.Room,
            _record.Order,
            _record.Y,
            _record.X,
            _record.TreasureObject,
            _record.Source)
        {
            SpawnMode = _data.RewardSpawnMode,
            GrabMode = _data.RewardGrabMode,
            SpawnDelayFrames = _data.SpawnDelay,
            InitialZPixels = _data.AboveScreenFallback,
            BounceCount = _data.BounceCount,
            Gravity = _data.Gravity,
            BounceSpeed = _data.BounceSpeed,
            SpawnSound = _data.SpawnSound,
            LandingSound = _data.LandingSound,
            InitialZAboveScreen = true,
            AboveScreenMargin = _data.AboveScreenMargin,
            AboveScreenFallback = _data.AboveScreenFallback
        });
    }

}

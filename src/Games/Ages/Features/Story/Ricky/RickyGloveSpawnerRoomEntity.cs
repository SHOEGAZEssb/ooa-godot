
namespace Oracles;

// INTERAC_RICKYS_GLOVE_SPAWNER $74 retains its slot while creating $60:$48.
internal sealed class RickyGloveSpawnerRoomEntity(GroundTreasureDatabaseRecord record,
    OracleSaveData save,InventoryState inventory,RoomEntityManager owner) :
    INativeInteractionRoomEntity,IFixedRoomEntity,IRoomEntityLifetime,IScreenTransitionPreloadRoomEntity
{
    private NativeInteractionState _state = null!;
    private bool _retired;
    public Node2D Node {get;}=new(){Name="RickyGloveSpawner_74",Visible=false};
    public bool Finished=>_retired || _state is not null && _state[0x40]==0;
    public bool NativeInitializationPending=>!Finished;
    public void BindNativeInteractionSlot(int slot)
    {
        if(record.NativeSpawnerId!=0x74 || save.Game!=OracleGame.Ages)
            throw new InvalidOperationException($"{record.Source}: native $74 requires the Ages glove-spawner record.");
        _state = new(owner.RuntimeState, slot);
        _state.InitializeHeader(0x74, 0);_state[0x4b] = record.Y;_state[0x4d] = record.X;
    }
    public void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns) => Initialize();

    private void Initialize()
    {
        if(Finished)return;
        if(GroundTreasureDatabase.ShouldSpawn(record,save,inventory))
        {
            if(!owner.InteractionSlotAvailable)return;
            owner.Spawn<GroundTreasurePickup>(new GroundTreasureRecordSpawn(record with
            {Y=_state[0x4b],X=_state[0x4d],NativeSpawnerId=-1},(byte)_state[0x4f]));
        }
        ReleaseNativeInteractionSlot();
    }
    public void ReleaseNativeInteractionSlot()
    {
        if(!_retired && _state is not null && _state[0x41]==0x74)
            _state.Clear();
        _retired=true;
    }
    public void SetTransitionDrawOffset(Vector2 offset) { }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Initialize();
        return ScreenTransitionPresentation.Hidden;
    }
}

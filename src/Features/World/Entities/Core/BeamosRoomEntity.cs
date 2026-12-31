
namespace Oracles;

internal sealed class BeamosRoomEntity(BeamosCharacter enemy, bool countsAsEnemy, int subId)
    : RoomEntityAdapter<BeamosCharacter>(enemy, enemy.SetTransitionDrawOffset, NativeObjectPool.Enemy),
        IFixedRoomEntity, IRoomEnemyCounterEntity, IScreenTransitionPreloadRoomEntity,
        INativeObjectGraphicsInitialization
{
    public bool CountsAsEnemy => countsAsEnemy;
    internal int NativeSubId => subId;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => Entity.InitializationPending
        ? EnemyDefinitionDatabase.For(AssetRoot).GraphicsHeader(EnemyId.Beamos) : null;
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame(frame.LinkTarget ?? frame.Player.EnemyContactPosition, spawns);
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Entity.InitializeState();
        return ScreenTransitionPresentation.Visible;
    }
}

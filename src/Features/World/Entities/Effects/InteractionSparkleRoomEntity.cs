
namespace Oracles;

// INTERAC$84:$00 state0 sets enabled bit$80 and angle-dependent visible81/82. Its handler
// continues during text, disabled-object updates and scrolling.
internal sealed class InteractionSparkleRoomEntity(InteractionSparkleEffect effect, bool externalPresentation = false) :
    FixedEffectRoomEntityAdapter<InteractionSparkleEffect>(effect, NativeObjectPool.Interaction),
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
    IAlwaysUpdateDuringScreenTransitionRoomEntity, IScreenTransitionPreloadRoomEntity,
    INativeObjectGraphicsInitialization, INativeInteractionRoomEntity
{
    internal InteractionSparkleEffect Sparkle => Entity;
    public Node2D? PresentationNode => externalPresentation ? null : Entity;
    public bool NativeInitializationPending => Entity.ElapsedUpdates == 0;
    public void OnRetired() { if (externalPresentation) Entity.QueueFree(); }
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => !Finished && Entity.ElapsedUpdates == 0
        ? InteractionGraphicsHeaders.For(Entity.AssetRoot).Get(0x84, Entity.Subid) : null;
    public void UpdateDuringScreenTransition(RoomEntityFrame frame) => Entity.UpdateFrame();
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.ElapsedUpdates == 0) Entity.UpdateFrame();
        return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }
}

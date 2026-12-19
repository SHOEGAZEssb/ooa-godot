
namespace Oracles;

// stationary collision recipient; only the existing mouth-target boundary is
// represented here. The native fixture executes the mask/effect dispatcher.
internal sealed class CompanionMouthProbe(int type, int mode, Vector2 position, bool vulnerable)
    : RoomEntityAdapter<Node2D>(new Node2D { Position = position }, static _ => { }, NativeObjectPool.None), IDimitriMouthTarget
{
    public int DimitriCollisionType => type;
    public int DimitriCollisionMode => mode;
    internal bool Swallowed { get; private set; }
    public bool OverlapsMouth(Rect2 hitbox, int mouthZ) =>
        !Swallowed && vulnerable && RoomEntityManager.ObjectCollisionZOverlaps(0, mouthZ, 7) &&
        RoomEntityManager.ObjectCollisionXYOverlaps(new Rect2(Node.Position - new Vector2(6, 6), new(12, 12)), hitbox);
    public void QueueSwallow() => Swallowed = true;
}

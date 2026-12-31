namespace Oracles;

internal sealed record BossShadowSpawn(
    Func<Vector2> ParentPosition,
    Func<int> ParentZ,
    Func<bool> ParentExists,
    int Size,
    int YOffset,
    Node2D? Parent = null) : RoomEntitySpawn(UpdateThisFrame: true)
{
    internal BossShadowSpawn(Node2D parent, Func<int> parentZ, Func<bool> parentExists,
        int Size, int YOffset) : this(() => parent.Position, parentZ, parentExists, Size, YOffset, parent) { }
}

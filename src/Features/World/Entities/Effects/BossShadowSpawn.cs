namespace Oracles;

internal sealed record BossShadowSpawn(
    Node2D Parent,
    Func<int> ParentZ,
    Func<bool> ParentExists,
    int Size,
    int YOffset) : RoomEntitySpawn(UpdateThisFrame: true);

namespace Oracle.Core;

/// <summary>The imported room layout and its native tile collision profile.</summary>
public readonly record struct RoomMetatileMap(RoomLayout Layout, byte CollisionIndex);

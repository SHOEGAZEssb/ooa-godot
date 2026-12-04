namespace Oracle.Core;

/// <summary>Imported metatiles, collision profile, and tile properties used by floor interactions.</summary>
public sealed record RoomFloorMap(RoomLayout Layout, byte CollisionIndex, MetatileProperties Metatiles);

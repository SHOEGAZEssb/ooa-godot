namespace Oracle.Core;

/// <summary>Physical layout and source tileset fields selected at room load.</summary>
public readonly record struct RoomEntry(LayoutAddress Layout, TilesetFields Tileset, byte Variant);

namespace Oracles;

/// <summary>Published by sidescrollUpdateActiveTile before item parents run.</summary>
public readonly record struct SideScrollActiveTiles(
    byte ActiveTile,
    SideScrollTileType ActiveType,
    SideScrollTileType BelowType)
{
    internal SideScrollTileType CombinedType => ActiveType | BelowType;
}

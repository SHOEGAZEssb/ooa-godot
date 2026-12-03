namespace Oracle.Core;

/// <summary>Resolve the supported instant stair descent and upward side-room exit from native warp tables.</summary>
public sealed class SideViewStairLink
{
    private readonly WarpCatalog _warps;
    private readonly DirectRoomLanding _return;

    private SideViewStairLink(WarpCatalog warps, LayoutAddress source, LayoutAddress destination, byte sourceTile,
        DirectRoomLanding entrance, DirectRoomLanding exit)
        => (_warps, Source, Destination, SourceTile, Entrance, _return) =
            (warps, source, destination, sourceTile, entrance, exit);

    public Game Game => _warps.Game;
    public LayoutAddress Source { get; }
    public LayoutAddress Destination { get; }
    public byte SourceTile { get; }
    public DirectRoomLanding Entrance { get; }

    /// <summary>Leave other warp kinds and nonreciprocal passages to their own transition handlers.</summary>
    public static SideViewStairLink? Find(WarpCatalog warps, WarpSurfaces surfaces, LayoutAddress source,
        byte sourceTile, byte revealedMetatile, byte collisionProfile)
    {
        if (warps.Game != surfaces.Game || source.Group is < 4 or >= 6 ||
            surfaces.ArrivalFacing(collisionProfile, revealedMetatile) is not { } returnFacing ||
            warps.FindTile(source.Group, source.Index, sourceTile) is not { UsedDefault: false, Request.Transition: 2 } choice ||
            choice.Request.Group < 6 || warps.Resolve(choice.Request) is not { Transition: 0xf3 } target)
            return null;

        var link = new SideViewStairLink(warps, source, new(choice.Request.Group, target.Room), sourceTile,
            new(target.Tile, (byte)ScreenEdge.Down), new(sourceTile, (byte)returnFacing));
        return link.ReturnAt((byte)(link.Entrance.Position.X >> 8)) is null ? null : link;
    }

    /// <summary>Check the native exit quadrant at the current position, not at a fixed fixture coordinate.</summary>
    public DirectRoomLanding? ReturnAt(byte x)
        => _warps.FindEdge(Destination.Group, Destination.Index, ScreenEdge.Up, x) is { Transition: 3 } request &&
            request.Group == Source.Group && _warps.Resolve(request) is { Transition: 4 } target &&
            target.Room == Source.Index && target.Tile == SourceTile ? _return : null;
}

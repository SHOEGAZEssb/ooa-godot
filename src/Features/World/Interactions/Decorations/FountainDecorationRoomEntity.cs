namespace Oracles;

// decoration.s: $80:$09/$0a shares the native animation and graphics lifecycle.
internal sealed partial class FountainDecorationRoomEntity : AnimatedDecorationRoomEntity
{
    internal FountainPlacement Placement { get; }
    internal bool RuinedPalette { get; }

    internal FountainDecorationRoomEntity(FountainPlacement placement, FountainDatabase data,
        OracleRuntimeState runtime, OracleSaveData? save, Action? loadPalette = null)
        : this(placement, data, runtime, data.Visual(placement.SubId),
            data.UsesRuinedPalette(placement.Group, placement.Room, save), loadPalette) { }

    private FountainDecorationRoomEntity(FountainPlacement placement, FountainDatabase data,
        OracleRuntimeState runtime, FountainVisual visual, bool ruined, Action? loadPalette)
        : base(data.AssetRoot, $"Fountain_{placement.SubId:x2}", placement.Position,
            visual.Sprite, visual.Animation, visual.TileBase, visual.Palette, runtime, 0x80,
            placement.SubId, static () => true, positionedOam: true,
            visibleFlags: placement.SubId == 9 ? (byte)0x83 : (byte)0x80,
            paletteOverrides: data.Palettes(ruined), onInitialized: placement.SubId == 10 ? loadPalette : null)
    {
        Placement = placement;
        RuinedPalette = ruined;
    }
}
